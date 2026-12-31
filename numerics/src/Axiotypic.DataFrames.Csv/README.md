# Axiotypic.DataFrames.Csv

Read and write UTF-8 CSV with the [import schema](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.Import/README.md).
This package brings in `Axiotypic.DataFrames.Import`, so the same schema can also read records and query results.

```shell
dotnet add package Axiotypic.DataFrames.Csv
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The [installation
guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app) shows how.

## Read, check and write the accepted rows

Case numbers are text. A blank duration means missing hours. A fee of zero means the participant paid nothing.
A blank fee or `NA` means nobody recorded it. Both examples print `1 rejected, 2 issues` and then `003`.
Case 002 has two bad fields. Neither field enters the frame.

### C#

```csharp
using System;
using System.IO;
using System.Text;
using System.Threading;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.DataFrames.Csv;

var id = Col.Named<string>("case");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var schema = FrameSchema.Create(id, hours.NullAs(double.NaN), fee);
var options = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA");

var ct = CancellationToken.None;
var text = "case,hours,fee\n001,0,0.00\n002,oops,bad\n003,2,NA";
using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
var result = await CsvFrames.ReadWithReportAsync(input, schema, options, ct);
Console.WriteLine($"{result.RejectedCount} rejected, {result.Issues.Count} issues");

using var output = new MemoryStream();
await CsvFrames.WriteAsync(output, result.Frame, schema, options, ct);
output.Position = 0;
var copy = CsvFrames.ReadFrame(output, schema, options);
Console.WriteLine(copy.Column(id)[1]);
```

### F#

```fsharp
open System.IO
open System.Text
open System.Threading
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.DataFrames.Csv

let run (ct: CancellationToken) =
    task {
        let id = Col.Named<string>("case")
        let hours = Col.Named<float>("hours")
        let fee = Col.Named<NaValue<decimal>>("fee")
        let schema = FrameSchema.Create(id, hours.NullAs(nan), fee)
        let options = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA")

        let text = "case,hours,fee\n001,0,0.00\n002,oops,bad\n003,2,NA"
        use input = new MemoryStream(Encoding.UTF8.GetBytes(text))
        let! result = CsvFrames.ReadWithReportAsync(input, schema, options, ct)
        printfn "%d rejected, %d issues" result.RejectedCount result.Issues.Count

        use output = new MemoryStream()
        do! CsvFrames.WriteAsync(output, result.Frame, schema, options, ct)
        output.Position <- 0L
        let copy = CsvFrames.ReadFrame(output, schema, options)
        printfn "%s" (copy.Column(id)[1])
    }

(run CancellationToken.None).GetAwaiter().GetResult()
```

## Choose a schema

- Use a required header. Names match exactly, including case and spaces. Use `fee.From("cost")` for a different
  source name or `fee.From(2)` for a zero-based position. Select repeated or blank names by position. Each input
  column can supply at most one field. The frame follows schema order and omits unselected columns.
- Use `WithMissingTokens` on the logical column. It replaces the list for that column. No arguments after the
  column clears the list. Compare the decoded field exactly, even if quoted. By default, both an empty string
  and `NA` are text. A missing token uses the field's NA value or explicit rule such as `hours.NullAs(double.NaN)`.
  A required field without a rule rejects the row.
- Use `CsvOptions.Invariant` for comma-separated invariant numbers. To read decimal commas, for example, set `Delimiter`
  to `';'` and `Culture` to `CultureInfo.GetCultureInfo("fr-FR")`. Decimal fields accept a sign, integer digits, an
  optional decimal separator and digits, and an optional signed exponent after `e` or `E`. As for other numbers in .NET,
  a hyphen is a minus sign even if the culture writes another dash, such as U+2212. It is not one if the culture's sign
  also has a direction mark, as in Arabic. Thousands separators are invalid. The [exact decimal check][decimals] accepts
  `10e-29` and rejects `1e-29`. Declare a token explicitly to read missing floating-point values as NaN.
- Declare `DateOnly` for a date such as `2024-02-29`. Only `yyyy-MM-dd` is valid, regardless of culture. A time or
  offset rejects the field. For `var visit = Col.Named<NaValue<DateOnly>>("visit")`, use
  `CsvOptions.Invariant.WithMissingTokens(visit, "NA")` to read and write missing dates as `NA`. Without that
  rule, both `NA` and `"NA"` fail with `InvalidFormat`. The preview leaves date text as text.
- Use the .NET round-trip format (`O`) for `DateTime` and `DateTimeOffset`. A `DateTime` is UTC or unspecified.
  A `DateTimeOffset` needs `Z` or a signed offset such as `+05:30`. Convert local times before export.
  `DateTime64` uses its ISO parser, which treats an absent offset as UTC and rounds down to milliseconds.
  Use a conversion from `string` on an import field for a different date format.
- Only Boolean and `DateTime64` fields may have white space around the value. Text keeps it. The other types reject it.

To inspect an unfamiliar file, call `CsvFrames.Preview(stream, 100, options)` or `CsvFrames.PreviewAsync`. Check
`SampledRecords` and each column's `SuggestedType`, `MissingCount` and `HasConflicts`. The preview matches missing
tokens by header name. It suggests Boolean, 64-bit integer, decimal or text. It keeps `001` and `-001` as text, promotes
integers mixed with exact decimals to decimal and leaves an all-missing column undecided. Incompatible types
yield text and a conflict flag. A malformed sample stops the preview. The preview **consumes the stream** and
may read ahead. Only the requested records count toward the sample. A malformed byte after the last sampled
record does not invalidate it. Rewind or reopen the stream before importing. Skip the preview on a one-use stream.

## Handle errors and limits

`ReadFrame` and `ReadFrameAsync` throw `FrameImportException` at the first invalid record. The reporting
variants skip the entire bad row. `SourceIndices` maps accepted rows to zero-based input records after the header.
Each issue includes the record's one-based starting line, even when a quoted field spans several lines.
A short or long record reports `WrongFieldCount` at the first absent or extra column. An unbound field has an
empty destination name and expected type `string`. A header with no data gives an empty frame.

The reader accepts an optional UTF-8 byte order mark and CRLF, LF or CR line endings. A blank line contains one
empty field. There is no comment syntax. Inside a quoted field, double a quote to escape it. A broken quote,
invalid UTF-8, absent header, I/O error or cancellation aborts the import. A caller owns the stream even on failure.
Both synchronous and asynchronous calls work without seeking.

A schema that does not fit the header throws `ArgumentException`. A broken quote, invalid UTF-8, an absent or overlong
header and input beyond the column or byte limit throw `InvalidDataException`. Input beyond the record limit throws
`InvalidOperationException`, as it does for records and database readers.

`CsvOptions.MaxBytes` defaults to 1 GiB, including the header, escapes and line endings. `CsvOptions.Limits`
defaults to 10 million data records including rejected ones, 4,096 columns, 1,048,576 UTF-16 code units per decoded
field and 32 saved issues. The reader discards excess field text while scanning to the end of the field. An
overlong data field rejects its row even in an unselected column. An overlong header or a row, column or byte
limit violation stops the read. When issue samples run out, `CountsByReason` still counts every error.

## Read in batches

Use `CsvFrames.ReadBatchesAsync(stream, schema, 1024, options, ct)` to read up to 1,024 rows at a time.
The [C# and F# examples][batches] apply one fitted predictor to every batch. Each frame owns its arrays. A header with
no data yields no frames. A missing header fails.

The parser reads the header once. Byte and row limits, record indices and line numbers span the entire file.
The first invalid record stops enumeration. An error or cancellation discards the unfinished batch.
Previously returned frames stay valid. To skip bad records and inspect issues, use `ReadWithReportAsync`.

The caller owns the stream. The parser can buffer bytes beyond the last row returned. Continue with the
same enumerator to read the next batch. After an early stop, the stream position may be inside a later row.

## Write a file that can be read back

`Write` and `WriteAsync` emit the selected fields in schema order with unique headers, CRLF and UTF-8 without a
byte order mark. A name alias becomes the output header. An ordinal must equal the output position. A converter
has no automatic inverse. Supply a plain output field for the converted value. Keep the schema with the file
because CSV stores no types, categories or labels.

To write a missing value, supply a token and a rule that preserves missingness. The writer uses the first token.
It rejects a present value whose formatted text matches any missing token for that column. Quoting cannot distinguish
the two. For example, .NET formats the decimal values `-0.00` and `0.00` alike. With invariant culture, both produce
`0.00`, so a token of `0.00` rules out either value.

The writer rejects text with a lone surrogate because UTF-8 cannot hold one. It can send a wide row in several blocks.
A failed or canceled write can leave an incomplete row in the destination.

The writer does not change text that a spreadsheet reads as a formula, such as text that starts with `=`, `+`, `-` or
`@`. If the text comes from other people, check it before you open the file in a spreadsheet.

[batches]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/ScoreBatches/README.md
[decimals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frames-decimal.md#read-exact-values
