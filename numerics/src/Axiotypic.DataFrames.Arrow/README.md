# Axiotypic.DataFrames.Arrow

Use this package to exchange a typed data frame with Python, R or another tool that reads
[Apache Arrow](https://arrow.apache.org/docs/format/Columnar.html). Only this adapter depends on Apache.Arrow.
Applications that use Axiotypic.DataFrames alone do not need it.

```shell
dotnet add package Axiotypic.DataFrames.Arrow
```

## Write and read a file

The two examples keep the date and the missing integer. Use `WriteStream` and `ReadStream` for the Arrow IPC stream
format, which has no file footer. Both readers combine the batches in order and leave the input open. Both writers
leave the destination open. Use an empty, seekable destination for a file. A stream can be nonseekable.

### C#

```csharp
using System;
using System.IO;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Arrow;
using Axiotypic.Numerics;

ReadOnlyDataFrame visits = [
    new ReadOnlySeries<DateOnly>([new DateOnly(2024, 2, 29), new DateOnly(2024, 3, 1)], "date"),
    new ReadOnlySeries<NaInt<int>>([4, NaInt<int>.Na], "hours")
];

using var file = new MemoryStream();
ArrowFrame.WriteFile(visits, file);
file.Position = 0;
var copy = ArrowFrame.ReadFile(file);
using var batch = ArrowFrame.ToRecordBatch(copy);
var frame = ArrowFrame.FromRecordBatch(batch);
Console.WriteLine(frame.Column<NaInt<int>>("hours")[1].IsNa);
```

### F#

```fsharp
open System
open System.IO
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Arrow
open Axiotypic.Numerics

let exchange () =
    let dates = [| DateOnly(2024, 2, 29); DateOnly(2024, 3, 1) |]
    let hours = [| NaInt<int>(4); NaInt<int>.Na |]
    let visits =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries<DateOnly>(dates, "date"),
            ReadOnlySeries<NaInt<int>>(hours, "hours")
        )

    use file = new MemoryStream()
    ArrowFrame.WriteFile(visits, file)
    file.Position <- 0L
    let copy = ArrowFrame.ReadFile(file)
    use batch = ArrowFrame.ToRecordBatch(copy)
    let frame = ArrowFrame.FromRecordBatch(batch)
    frame.Column<NaInt<int>>("hours").[1].IsNa

printfn "%b" (exchange ())
```

`FromRecordBatch` copies the data. The caller can dispose the input batch as soon as the call returns.
`ToRecordBatch` also copies the data. The caller owns the returned batch and must dispose it.

## Type rules

A nullable field from another tool uses the matching `NaInt<T>`, `NaFloat<T>` or `NaValue<T>` wrapper, even if the
current batch has no gaps. The adapter writes a frame's original series type to the field so a round trip also keeps
plain floating-point and string columns.

| Series | Arrow | Exact conversion rules |
| --- | --- | --- |
| Signed and unsigned integers | Same width and sign, 8 to 64 bits | The largest value is reserved for NA in a nullable integer. For example, a nullable byte cannot store 255. Use a wider integer in the source or mark a field without gaps as nonnullable. |
| Half, float, double | Same width | The writer turns NaN into null. The reader rejects a present NaN because the frame would treat it as missing. |
| bool | Boolean | A null requires a nullable field. |
| string, char | UTF-8 | A character must fit one UTF-16 code unit. The reader also accepts `large_string`, which pandas 3 writes by default. The writer always uses `string`. |
| decimal | decimal128 | The writer uses a common scale. Values must fit 38 digits together. The reader requires an exact .NET decimal, with no rounding. Trailing zeros can change. |
| DateOnly | date32 | The reader also accepts date64 with whole days. |
| DateTime | Timestamp without a zone or in UTC | All present values must have the same kind. Local time is unsupported. |
| DateTimeOffset | Timestamp in UTC or with a fixed offset | One offset per column. Named zones with time rules cannot be represented. |
| DateTime64 | UTC timestamp in milliseconds | The adapter keeps the series type in field metadata. |
| Categories | Dictionary | Text levels can be `string` or `large_string`. All batches must share the same levels, including unused levels, and the same ordered flag. Custom comparisons, null levels and duplicate levels are unsupported. |

Dictionary levels must match the declared type, including the decimal scale and timestamp unit. Use `NaValue<string>`
for a categorical string column with gaps.

**Set the type of whole-number IDs in pandas.** By default, pandas stores a column with gaps as `float64`. The file then
already holds 9007199254740992 in place of 9007199254740993, and `ArrowFrame` cannot tell. Choose `Int64` when you make
the column, because a later conversion does not bring the number back:

```python
ids = pd.array([9007199254740993, None], dtype="Int64")  # ReadFile gives 9007199254740993 and NA
```

For timestamps from other tools, a zone gives a `DateTimeOffset` and no zone gives an unspecified `DateTime`.
Seconds, milliseconds, microseconds and nanoseconds must fit whole 100 ns ticks in the .NET date range. The writer
uses microseconds unless a value needs nanoseconds. In that case every value must fit a signed 64-bit nanosecond count
from the Unix epoch.

The writer stores the frame name in schema metadata under `axiotypic.name`. Field metadata holds the series type
label in `axiotypic.type`, an optional `axiotypic.unnamed` flag and the typed JSON value label collection in
`axiotypic.labels.v1`. A null name becomes an empty field name with `axiotypic.unnamed` set to `true`. An empty
name without the flag stays empty. Remove the flag if you give the field a name in another tool. If a tool drops
the metadata, the adapter loses the extra distinctions and labels. It discards unrecognized metadata on import.

## Limits and errors

The readers accept up to 4,096 fields, 16,777,216 rows, 33,554,432 cells and 1,048,576 levels per dictionary. The IPC
readers buffer one input of up to 256 MiB. They accept up to 65,536 dictionary and record batches and 8 MiB per
metadata message or file footer. They require an end marker and uncompressed data with full dictionaries.

A conversion that would lose a value throws `InvalidDataException`. The error lists the field numbers and names.
The adapter rejects 128-bit integers, nested data and other types outside the table. The writer checks the columns
before it writes to the destination.
