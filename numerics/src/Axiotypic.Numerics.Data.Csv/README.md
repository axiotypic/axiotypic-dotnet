# Axiotypic.Numerics.Data.Csv

Read and write UTF-8 CSV with the [Data import schema](../Axiotypic.Numerics.Data/README.md).
Add a project reference to [Axiotypic.Numerics.Data.Csv.csproj](Axiotypic.Numerics.Data.Csv.csproj)
to try the draft API. This project does not publish a package.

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
using Axiotypic.Numerics;
using Axiotypic.Numerics.Data;
using Axiotypic.Numerics.Data.Csv;

var id = Col.Named<string>("case");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var schema = FrameSchema.Create(id, hours.NullAs(double.NaN), fee);
var options = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA");

var ct = CancellationToken.None;
var text = "case,hours,fee\n001,0,0.00\n002,oops,bad\n003,2,NA";
using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
var result = await Csv.ReadWithReportAsync(input, schema, options, ct);
Console.WriteLine($"{result.RejectedCount} rejected, {result.Issues.Count} issues");

using var output = new MemoryStream();
await Csv.WriteAsync(output, result.Frame, schema, options, ct);
output.Position = 0;
var copy = Csv.ReadFrame(output, schema, options);
Console.WriteLine(copy.Column(id)[1]);
```

### F#

```fsharp
open System.IO
open System.Text
open System.Threading
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Numerics.Data
open Axiotypic.Numerics.Data.Csv

let run (ct: CancellationToken) =
    task {
        let id = Col.Named<string>("case")
        let hours = Col.Named<float>("hours")
        let fee = Col.Named<NaValue<decimal>>("fee")
        let schema = FrameSchema.Create(id, hours.NullAs(nan), fee)
        let options = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA")

        let text = "case,hours,fee\n001,0,0.00\n002,oops,bad\n003,2,NA"
        use input = new MemoryStream(Encoding.UTF8.GetBytes(text))
        let! result = Csv.ReadWithReportAsync(input, schema, options, ct)
        printfn "%d rejected, %d issues" result.RejectedCount result.Issues.Count

        use output = new MemoryStream()
        do! Csv.WriteAsync(output, result.Frame, schema, options, ct)
        output.Position <- 0L
        let copy = Csv.ReadFrame(output, schema, options)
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
- Use `CsvOptions.Invariant` for comma-separated invariant numbers. To read decimal commas, for example,
  set `Delimiter` to `';'` and `Culture` to `CultureInfo.GetCultureInfo("fr-FR")`. Decimal fields accept a sign,
  integer digits, an optional decimal separator and digits, and an optional signed exponent after `e` or `E`.
  As for other numbers in .NET, a hyphen is a minus sign even if the culture writes another dash, such as U+2212.
  It is not one if the culture's sign also has a direction mark, as in Arabic.
  Thousands separators are invalid. The [exact decimal check](../../../docs/data-frames-decimal.md#read-exact-values)
  accepts `10e-29` and rejects `1e-29`. Declare a token explicitly to read missing floating-point values as NaN.
- Use the .NET round-trip format (`O`) for `DateTime` and `DateTimeOffset`. A `DateTime` is UTC or unspecified.
  A `DateTimeOffset` needs `Z` or a signed offset such as `+05:30`. Convert local times before export.
  `DateTime64` uses its ISO parser, which treats an absent offset as UTC and rounds down to milliseconds.
  Use a conversion from `string` on an import field for a different date format.
- Only Boolean and `DateTime64` fields may have white space around the value. Text keeps it. The other types reject it.

To inspect an unfamiliar file, call `Csv.Preview(stream, 100, options)` or `Csv.PreviewAsync`. Check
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

`CsvOptions.MaxBytes` defaults to 1 GiB, including the header, escapes and line endings. `CsvOptions.Limits`
defaults to 10 million data records including rejected ones, 4,096 columns, 1,048,576 UTF-16 code units per decoded
field and 32 saved issues. The reader discards excess field text while scanning to the end of the field. An
overlong data field rejects its row even in an unselected column. An overlong header or a row, column or byte
limit violation stops the read. When issue samples run out, `CountsByReason` still counts every error.

## Read in batches

Use `Csv.ReadBatchesAsync(stream, schema, 1024, options, ct)` to read up to 1,024 rows at a time.
The [C# and F# examples](../../../learning/samples/ScoreBatches/README.md) apply one fitted predictor
to every batch. Each frame owns its arrays. A header with no data yields no frames. A missing header fails.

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

The writer uses the first missing token. It rejects missing values without a token or a rule that preserves missingness.
It also rejects any present value whose formatted text matches any missing token for that column. Quoting cannot
distinguish these cases. It rejects text with a lone surrogate, because UTF-8 cannot hold one. The writer can send a
wide row in several blocks. A failed or canceled write can leave an incomplete row in the destination.

The writer does not change text that a spreadsheet reads as a formula, such as text that starts with `=`, `+`, `-` or
`@`. If the text comes from other people, check it before you open the file in a spreadsheet.

## Parser choice

The [plan](../../../docs/data-frames-plan.md#stage-2-import-without-losing-information) calls for independent
limits on decoded fields, columns and bytes. We tested two .NET parsers in Release on a non-seekable stream
with one-byte reads. We read the header as data and set the separator to comma. Both kept duplicate names,
split UTF-8 characters, quoted newlines, doubled quotes, blank records and empty final fields. Both rejected
an unclosed quote and a 9,001-field record with a small buffer limit. Both observed a pre-canceled read.

- [CsvHelper 34.1.0](https://www.nuget.org/packages/CsvHelper/34.1.0) (MS-PL or Apache-2.0, 296 KiB assembly)
  rejected a stray quote with `MalformedData` set to `Throw` and `SkipEmptyLines` disabled. It returned `12345`
  from `12345,6` with `MaxRecordSize` set to 4. We need a separate limit on the decoded field.
- [Sylvan.Data.Csv 1.4.4](https://www.nuget.org/packages/Sylvan.Data.Csv/1.4.4) (MIT, 97 KiB assembly)
  with `BufferSize` 256 and `MaxBufferSize` 512 accepted a quote in unquoted text and skipped a literal
  `#comment` record. Publishing the probe with Native AOT reported trim warning `IL2104` for this assembly.

Both ran under Native AOT on Arm64 macOS without extra runtime packages on .NET 11. To enforce the limits before
either parser stored a whole record, the adapter would have to track delimiters, quotes and escapes itself.
[CsvRecords](CsvRecords.cs) does that once for both reads and previews.
