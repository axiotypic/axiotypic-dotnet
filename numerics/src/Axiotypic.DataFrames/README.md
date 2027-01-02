# Axiotypic.DataFrames

Labeled series and data frames, with categories, value labels, missing values and JSON. A series holds the values of one
column, and a data frame holds columns of equal length. For the mean, quantiles and other statistics of a column, use
[Axiotypic.Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md).

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The [installation
guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app) shows how.

```csharp
using Axiotypic.DataFrames;

var clinic = Series.Create(["A", "B", "A"], "clinic");
var minutes = Series.Create([30.0, 45, 60], "minutes");
DataFrame visits = [clinic, minutes];
var hours = minutes / 60; // 0.5, 0.75, 1
```

```fsharp
open Axiotypic.DataFrames

let clinic = Series.Create([| "A"; "B"; "A" |], "clinic")
let minutes = Series.Create([| 30.0; 45.0; 60.0 |], "minutes")
let visits = DataFrame.Create(clinic, minutes)
let hours = minutes / 60.0 // 0.5, 0.75, 1
```

`SeriesPrimitives` holds element-wise math on series. Its operations create a new series, keep the name and drop
categories and value labels. To write into an existing buffer or to work in place, call `TensorPrimitives` with
`AsSpan()` and `AsReadOnlySpan()`.

The
[F# module](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.FSharp/README.md)
finds typed columns and works in pipelines.

## Series storage

A series holds one of the 42 element types that `SeriesDataType` tags. The `IEquatable<T>` constraint
cannot name them, so generic code checks `Series<T>.IsSupported`. Every creation path throws
`ArgumentException` for any other type before it allocates or copies.

A `decimal` series stores ordinary .NET decimals, including zero and both extrema. Use `NaValue<decimal>` when
a value can be missing. Its default value is NA. Both forms store present decimals unboxed in arrays and spans.
Reading a present decimal through `SeriesValue`, which the indexer of a frame row returns, boxes it. Use the typed column
for repeated calculations, or `row.GetValue<decimal>(0)` for one cell.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics; // for Mean

var amounts = Series.Create([1m, 1.0000000000000001m]);
decimal total = amounts.SumChecked();   // 2.0000000000000001
decimal average = amounts.Mean();       // 1.00000000000000005
```

The default sum, mean, extrema and median use decimal arithmetic for decimal inputs. Ordinary decimal rounding applies,
including division in a mean. Checked accumulation can overflow even if the final mean would fit. General quantiles
require an explicit IEEE 754 result type as in `amounts.Quantile<decimal, double>(0.25)`. Conversion can round
distinct decimals to the same value. The same rules apply to tensor reductions. For F# arrays with units of measure, use
`Axiotypic.Statistics.FSharp` and `Measured.meanDecimal`.

In this example, one participant paid nothing and the next has no recorded fee. The frame keeps that distinction
and the two decimal places in `12.50` when it passes through JSON.

```csharp
using System.Text.Json;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Serialization;

NaValue<decimal>[] fees = [0m, NaValue<decimal>.Na, 12.50m];
DataFrame frame = [Series.Create(fees, name: "fee")];
var options = DataFrameJsonSharedOptions.SourceGenerated;
var json = JsonSerializer.Serialize(frame, options);
var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;
bool missing = copy.Rows[1][0].ToNaDecimal().IsNa;      // true
byte scale = copy.Rows[2][0].ToNaDecimal().Value.Scale; // 2
```

```fsharp
open System.Text.Json
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Serialization

let present (value: decimal) = NaValue<decimal>.op_Implicit(value)
let fees = [| present 0M; NaValue<decimal>.Na; present 12.50M |]
let frame = DataFrame.Create(Series.Create(fees, name = "fee"))
let options = DataFrameJsonSharedOptions.SourceGenerated
let json = JsonSerializer.Serialize(frame, options)
let copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options) |> nonNull
let missing = (copy.Rows[1][0]).ToNaDecimal().IsNa // true
let scale = (copy.Rows[2][0]).ToNaDecimal().Value.Scale // 2
```

Use `ToDecimal()` for a plain decimal cell and `ToNaDecimal()` for a cell that allows NA. Each rejects the other
tag. Check `HasValue` before reading `Value`. The series reports numeric data, but `NaValue<decimal>` does not
implement generic arithmetic. Before calling `Mean` or `SumChecked`, decide how to handle missing values and
extract the decimals. Here the two recorded fees have a mean of 6.25. Replacing the missing fee with zero
would count a third fee and lower the mean.

Choose what to share when creating a series or taking a slice. Both mutable and read-only series offer these slices.

| Call | Elements | Categories and value labels |
| --- | --- | --- |
| `Series.Wrap(array)` or `Series.Wrap(memory)` | Shared | Shared if supplied with the array |
| `Series.Copy(array)` or `Series.Copy(span)` | Copied | Copied if supplied with the array |
| `x.Slice(start, length)` | Shared | Shared if already present |
| `x.SliceWithCopiedMetadata(start, length)` or `x.Slice(start, length, copy: true)` | Shared | Copied |
| `x.CopySlice(start, length)` | Copied | Copied |

```csharp
int[] values = [1, 2];
var shared = Series.Wrap(values);
var copy = Series.Copy(values);
var view = shared.SliceWithCopiedMetadata(0, 1);
var snapshot = shared.CopySlice(0, 1);
values[0] = 3; // shared[0] and view[0] are 3. Both copies still hold 1.
var colors = Series.Repeat("red", 2);
```

```fsharp
let values = [| 1; 2 |]
let shared = Series.Wrap values
let copy = Series.Copy values
let view = shared.SliceWithCopiedMetadata(0, 1)
let snapshot = shared.CopySlice(0, 1)
values[0] <- 3
let colors = Series.Repeat("red", 2)
```

`Series.Repeat("red", 2)` fills both slots. `Series.Create<string>(2, name: "red")` names two empty slots. Fill null
string slots before writing JSON.

Constructors, `Create` and implicit conversions wrap an array or `Memory<T>`. A span, tensor, collection expression,
length, scalar or JSON input gives a series its own array. `AsReadOnly` and the `With` methods share the elements.
`AsReadOnly` shares the categories of a categorical series and takes a snapshot of its value labels.
Writes through the array bypass the indexer's category check and remain visible to read-only views.

Equality compares the name and the elements. The hash uses only the element type and the length, so a
series used as a key stays findable after its name or elements change.

### Plain dates

Use `DateOnly` for a birthday or a visit date. It records a calendar day with no time or time zone.
Use `NaValue<DateOnly>` if the date can be missing. The first day, `0001-01-01`, is a present date.

```csharp
using Axiotypic;
using Axiotypic.DataFrames;

var leapDay = new DateOnly(2024, 2, 29);
var visit = Series.Create([leapDay, new DateOnly(2024, 3, 1)], "visit");
var followUp = Series.Create<NaValue<DateOnly>>([leapDay, default], "follow_up");
var frame = DataFrame.Create(visit, followUp);
DateOnly first = frame.Rows[0][0].ToDateOnly();
bool missing = frame.Rows[1][1].ToNaDateOnly().IsNa; // true
```

```fsharp
open System
open Axiotypic
open Axiotypic.DataFrames

let leapDay = DateOnly(2024, 2, 29)
let visit = Series.Create([| leapDay; DateOnly(2024, 3, 1) |], "visit")
let dates = [| NaValue<DateOnly>.op_Implicit(leapDay); NaValue<DateOnly>.Na |]
let frame = DataFrame.Create(visit, Series.Create(dates, "follow_up"))
let first = (frame.Rows[0][0]).ToDateOnly()
let missing = (frame.Rows[1][1]).ToNaDateOnly().IsNa // true
```

Dates sort in calendar order unless an ordered category set specifies another order. Missing dates form a
group of their own. A missing date never matches another missing date in a join.

### Times and UTC offsets

Read a `DateTime` or `DateTimeOffset` cell with `row.GetValue<T>(columnIndex)` or from the typed column. Both return the
value as it was stored. The row's indexer returns a `SeriesValue`, which keeps less:

| Column | `row.GetValue<T>(0)` | `row[0]` |
| --- | --- | --- |
| `DateTime` | The same ticks and `Kind` | The same ticks, always marked as UTC |
| `DateTimeOffset` | The same local time and offset | The same instant with an offset of zero |

In this example, the indexer turns a local 09:00 into 09:00 UTC and moves the arrival to the day before.

```csharp
using Axiotypic.DataFrames;

var opened = Series.Create([new DateTime(2024, 5, 1, 9, 0, 0, DateTimeKind.Local)], "opened");
var arrived = Series.Create([new DateTimeOffset(2024, 5, 1, 0, 30, 0, TimeSpan.FromHours(1))], "arrived");
var frame = DataFrame.Create(opened, arrived);
var row = frame.Rows[0];
DateTimeKind kind = row.GetValue<DateTime>(0).Kind;             // Local
DateTimeOffset exact = row.GetValue<DateTimeOffset>(1);         // May 1, 00:30 +01:00
DateTimeOffset same = frame.Column<DateTimeOffset>("arrived")[0];
DateTimeOffset shifted = row[1].ToDateTimeOffset();             // April 30, 23:30 +00:00
```

```fsharp
open System
open Axiotypic.DataFrames

let opened = Series.Create([| DateTime(2024, 5, 1, 9, 0, 0, DateTimeKind.Local) |], "opened")
let arrived = Series.Create([| DateTimeOffset(2024, 5, 1, 0, 30, 0, TimeSpan.FromHours 1.) |], "arrived")
let frame = DataFrame.Create(opened, arrived)
let row = frame.Rows[0]
let kind = row.GetValue<DateTime>(0).Kind // Local
let exact = row.GetValue<DateTimeOffset>(1) // May 1, 00:30 +01:00
let same = frame.Column<DateTimeOffset>("arrived")[0]
let shifted = row[1].ToDateTimeOffset() // April 30, 23:30 +00:00
```

`GetValue` works for every element type and converts nothing. The type must be the column's own, so a column of
`NaValue<DateTime>` needs `GetValue<NaValue<DateTime>>`. Another type throws `ArgumentException`, and a position outside
the row throws `ArgumentOutOfRangeException`. A `string` cell can be null, and the C# compiler warns if you do not check.

A saved row of a `DataFrame` reads the columns that the frame holds now. `GetValue` checks only the column that you ask
for. If that column has the right type but no longer contains the row, it throws `IndexOutOfRangeException`. For example,
after a column of two values replaces one of three, rows 0 and 1 still work and row 2 throws.

## Data frames

A data frame holds series of equal length as its columns. A `DataFrame` can gain, lose and replace columns. It names each
unnamed column with its position, or with the next free number. A `ReadOnlyDataFrame` keeps the columns and names that
it was given. On both frames, `RowCount` equals `Rows.Count` and `ColumnCount` equals `Count`.

Assigning `frame["new"] = column` renames the series wherever it is used. Use `SetSharedColumn` to give the frame its
own name for the same values. It replaces the first matching column or appends a new one. The name indexer returns
null for a missing column and rejects null on assignment. Check `TryGetValue` before using a label lookup result.
A failed lookup returns the type's default, which can be null or a valid value such as zero.

```csharp
var column = Series.Repeat("red", 2).WithName("color");
column.ValueLabels.Add("red", "Red");
var first = DataFrame.Create(column);
var second = new DataFrame();
second.SetSharedColumn("shade", column); // first still has "color"
var size = (second.RowCount, second.ColumnCount); // (2, 1)
if (column.ValueLabels.TryGetValue("Red", out var color))
    Console.WriteLine(color.Length);
```

```fsharp
let column = Series.Repeat("red", 2).WithName("color")
column.ValueLabels.Add("red", "Red")
let first = DataFrame.Create column
let second = DataFrame()
second.SetSharedColumn("shade", column)
let size = second.RowCount, second.ColumnCount // (2, 1)
match column.ValueLabels.TryGetValue "Red" with
| true, color -> printfn "%s" color
| _ -> ()
```

`Create` takes the columns in order. C# can also use a collection expression.

```csharp
var age = ReadOnlySeries.Create([34, 51], name: "age");
var income = ReadOnlySeries.Create([31.5, 48.0], name: "income");

var frame = ReadOnlyDataFrame.Create(age, income);
ReadOnlyDataFrame same = [age, income];

var row = frame.Rows[1];
double second = row[1].ToFloat64(); // 48
```

```fsharp
open Axiotypic.DataFrames

let age = ReadOnlySeries.Create([| 34; 51 |], name = "age")
let income = ReadOnlySeries.Create([| 31.5; 48.0 |], name = "income")

let frame = ReadOnlyDataFrame.Create(age, income)
let row = frame.Rows[1]
let second = row[1].ToFloat64() // 48

// An array of columns with different element types needs its type.
let columns: ReadOnlySeries array = [| age; income |]
let same = ReadOnlyDataFrame.Create columns
```

`Create` copies the list of columns but not the series, so a frame sees later writes to the storage of its columns. If
you pass a `ListCollection<Series>`, the `DataFrame` keeps that list instead of a copy.

### Print a frame

`Console.WriteLine` shows a frame, a series or the result of `Describe` as a table:

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Numerics; // for NaFloat

var dose = Series.Create<NaFloat<double>>([1234.5678, NaFloat<double>.Na, 0.5], name: "dose");
var site = Series.Create(["north", "south", "south"], name: "site");
var trial = new DataFrame("trial") { dose, site };
Console.WriteLine(trial);
```

```fsharp
open System
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.DataFrames

let present (value: float) = NaFloat<float>.op_Implicit value
let dose = Series.Create([| present 1234.5678; NaFloat<float>.Na; present 0.5 |], name = "dose")
let site = Series.Create([| "north"; "south"; "south" |], name = "site")
let trial = DataFrame.Create(dose, site)
trial.Name <- "trial"
Console.WriteLine trial
```

```text
trial

   dose  site
-------  -----
1234.57  north
     NA  south
    0.5  south

3 rows and 2 columns.
Some numbers are rounded to 6 significant digits or to a whole number.
```

- **Rows.** At most 20 show, from the start and the end, and the table says how many are left out. It reads only the rows
  that it shows, so a long frame costs no more to print than a short one.
- **Columns.** At most 100 show, from the start and the end, and a note says how many are left out. Set `MaxColumns` to
  change the limit, or to `null` to show them all.
- **Numbers.** Only floating-point numbers are rounded. A `decimal` keeps all its digits.
- **Words.** `NA` is a missing value, `NaN` is a number that is not one and `NULL` is a null string. A string that holds
  one of these words looks the same.
- **Value labels.** A column with value labels shows the stored values, which are what your code compares and
  calculates with.
- **Culture.** The text is the same on every machine. Dates look like `2026-12-08`.

To choose the limits or the culture, or to fit the width of a terminal, use a writer from
[Axiotypic.Content](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md):

```csharp
using Axiotypic.Content;

using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { MaxRows = 50, MaxDigits = 4 });
page.Write(trial);
```

```fsharp
open Axiotypic.Content

use page = new ConsoleContentWriter(Console.Out, ContentOptions(MaxRows = 50, MaxDigits = 4))
page.Write trial
```

At a terminal that is too narrow, the writer leaves out more columns from the middle and says how many.

### Bind columns by name and type

Use `frame.Column<double>("hours")` to require one column named `hours` that stores `double` values.
To reuse that requirement, give it a name with `Col.Named<double>("hours")`. A reference holds no data.
The examples ask for the site first even though it is the second column.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var schema = FrameSchema.Create(site, hours);

ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([0d, 2d], name: "hours"),
    ReadOnlySeries.Create(["A", "B"], name: "site")
];
var columns = visits.Bind(schema);
var secondSite = columns.Column(site)[1]; // "B"
var mean = columns.Column(hours).Mean();  // 1
var first = visits.Column<double>(0);     // the same series as visits.Column(hours)
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let schema = FrameSchema.Create(site, hours)

let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2. |], name = "hours"),
        ReadOnlySeries.Create([| "A"; "B" |], name = "site")
    )

let columns = visits.Bind(schema)
let secondSite = columns.Column(site)[1] // "B"
let mean = columns.Column(hours).Mean<float>() // 1
let first = visits.Column<float>(0) // the same series as visits.Column(hours)
```

These calls work on any `IReadOnlyDataFrame`. Names must be nonblank and match by ordinal, case-sensitive
comparison. If two columns are called `hours`, the exception gives both positions, even when only one column
holds `double`. The name indexer still returns the first match. Use a zero-based position for an unnamed or
repeated column. A lookup never converts values. For example, a `decimal` column cannot supply `NaValue<decimal>`.

For built-in series, `ReadOnlyDataFrame` indexes names once for both `Column` and `Bind`. On mutable frames,
custom frames or frames with custom series, `Column` scans names on each call and `Bind` indexes them in one
pass. A binding shares the selected series, so later edits to their values are visible. Bind again after
replacing a column or changing a name.

A caller can replace a series through a shared `ListCollection<Series>` without going through the frame.
For these frames and custom frames, even a lookup by position checks all column lengths. Unequal lengths
cause an `ArgumentException`. A binding made before the replacement keeps the original series and row count.

Call `DescribeColumns()` for the names, positions, types and category sets. It reads no cells.
The category sets remain shared.

`Check` reports all missing, ambiguous and mistyped fields in schema order. Extra columns are allowed.
Set `exact` to reject extras, including unnamed columns. This still allows a different column order.

```csharp
var required = FrameSchema.Create(hours, Col.Named<int>("score"));
var check = visits.Check(required, exact: true);
// "score" is missing. "site" at index 1 is extra.
foreach (var issue in check.Issues)
    Console.WriteLine(issue.Code);
```

```fsharp
let required = FrameSchema.Create(hours, Col.Named<int>("score"))
let check = visits.Check(required, exact = true)
// "score" is missing. "site" at index 1 is extra.
for issue in check.Issues do
    printfn "%A" issue.Code
```

### Select rows and columns

Keep visits with a recorded duration and convert hours to minutes. A zero counts as recorded.
Use the same selection for the frame and the weights so that each weight stays with its visit.

```csharp
using Axiotypic.DataFrames;

var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([0d, double.NaN, 2d], "hours"),
    ReadOnlySeries.Create(["A", "A", "B"], "site")
];
double[] weights = [1, 3, 2];
var kept = visits.SelectRows(hours.IsPresent()); // rows 0 and 2
var knownWeights = kept.Apply(weights);          // [1, 2]
var report = visits.SelectColumns(site, hours)
    .TakeRows(kept)
    .WithColumn(hours.Map("minutes", h => 60 * h))
    .DropColumns(hours)
    .RenameColumn(site, "clinic");
// clinic = ["A", "B"], minutes = [0, 120]
```

The F# pipeline uses the `Axiotypic.DataFrames.FSharp` package.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; nan; 2. |], "hours"),
        ReadOnlySeries.Create([| "A"; "A"; "B" |], "site")
    )

let weights = [| 1.; 3.; 2. |]
let kept = visits |> Frame.selectRows (hours.IsPresent()) // rows 0 and 2
let knownWeights = kept.Apply(weights) // [| 1.; 2. |]
let report =
    visits
    |> Frame.selectColumns [ site; hours ]
    |> Frame.takeRows kept
    |> Frame.withColumn (hours.Map("minutes", fun h -> 60. * h))
    |> Frame.dropColumns [ hours ]
    |> Frame.renameColumn site "clinic"
// clinic = [| "A"; "B" |], minutes = [| 0.; 120. |]
```

`SelectColumns` follows your order. `DropColumns` keeps the original order. Each reference must match one column
and appear only once. Use `RenameColumn(0, "clinic")` for an unnamed or repeated name. The result must have
unique names. A frame with rows must keep at least one column.

`WithColumn` replaces an existing name in place or adds a new column at the end. Pass a named series of
matching length or a calculation such as `hours.Map(h => h * 2)`. The calculation reads the input once,
including missing values, and produces a column without categories or labels. Chain calls to use a result
in the next calculation. If your calculation or predicate throws, the operation stops and propagates
the exception. The frame operations leave the input alone. Keep callbacks free of side effects.

Use `visits.FilterRows(hours.Matches(h => h > 0))` when only the frame needs filtering. Both `FilterRows`
and `SelectRows` also accept a Boolean array with one entry per row. `IsPresent()` excludes null, NA and NaN.
It keeps both infinities. Use `MatchesNullable` when the answer can be unknown.

`TakeRows([2, 0, 2])` copies rows in that order, including the repeat. To reuse the positions, call
`var first = RowSelection.Create(3, [2, 0, 2])`. If `next` selects rows from that result, `first.Then(next)` gives
their positions in the original frame. A selection checks the input length. It cannot detect a different
order in another array of the same length.

`SelectRows` returns a `RowSelection`. Operations that produce a frame return a `ReadOnlyDataFrame`.
Keep the source stable during the call.

| Operation | What the result shares |
| --- | --- |
| Select, drop, rename or supply a series | Built-in series share values. Renaming leaves the source name alone. |
| `SliceRows(start, length)` | A range of the built-in values, even when the input is mutable. |
| `TakeRows`, `FilterRows` or `Snapshot()` | Each copies values, categories and labels. Unused levels and their order survive an empty selection. |

Views share existing category membership. A view of a mutable series copies its value labels.
For a custom series that only exposes a span, even a view copies the values and metadata. The span length
must match `Length`. The copy rejects a series whose `IsCategorical` flag disagrees with its category set.

### Calculate and filter with several columns

Subtract each participant's first score from their second. Then find participants at site A whose second
score exceeded 6.

```csharp
using Axiotypic.DataFrames;

var before = Col.Named<int>("before");
var after = Col.Named<int>("after");
var site = Col.Named<string>("site");
ReadOnlyDataFrame scores = [
    ReadOnlySeries.Create([5, 6, 4], "before"),
    ReadOnlySeries.Create([6, 8, 7], "after"),
    ReadOnlySeries.Create(["A", "B", "A"], "site")
];
var change = Col.Map(before, after, "change", (b, a) => a - b);
var report = scores.WithColumn(change); // change = [1, 2, 3]
var atA = site.Matches(s => s == "A");
var high = after.Matches(a => a > 6);
var selected = report.FilterRows(atA.And(high)); // row 2, change 3
var either = scores.SelectRows(atA.Or(high));    // rows 0, 1 and 2
var elsewhere = scores.SelectRows(atA.Not());    // row 1

var gain = Col.Matches(site, before, after, (s, b, a) => s == "A" && a - b > 1);
var improved = scores.FilterRows(gain); // row 2
```

`Col.Map`, `Col.Matches` and `Col.MatchesNullable` take two or three references. The columns can have
different types. Each call to `WithColumn`, `SelectRows` or `FilterRows` checks all the names and types before
it calls your function, even for a condition it will skip. Each name must identify one column. The function
receives values in row order, including missing values. A calculated column owns its values and has no
categories or labels. If a function throws, the operation stops and passes the exception to the caller.

`MatchesNullable` lets the function return null for an unknown answer. With hours `[0, 2, 0, 2, NaN]`, the following
condition selects rows 1 and 3. Its negation selects rows 0 and 2.

```csharp
var hours = Col.Named<double>("hours");
var aboveOne = hours.MatchesNullable(h => double.IsNaN(h) ? null : h > 1, UnknownRowPolicy.Discard);
```

`And` skips the right test when the left is false. `Or` skips it when the left is true. An unknown left
result needs the right test. False settles `And`, true settles `Or`, and otherwise the result remains
unknown. `Not` leaves unknown unchanged.

Only the final result uses the policy. The default, `Reject`, throws `InvalidOperationException` at the first
unknown result and reports its zero-based row number. `Keep` includes unknown rows and `Discard` excludes them.
Use the same policy for both nullable conditions. `And` and `Or` throw `ArgumentException` when you combine
different policies. `Matches` and `IsPresent` work with any policy.

### Clean and group rows

Each row represents a participant. Trim the site names before grouping so that `" A "` and `"A"` count
toward the same site. Omit missing hours only from the mean. See also the [F# example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.FSharp/README.md#clean-and-group-rows).

```csharp
using System.Collections.Generic;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var visits = ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create([0.0, 2, 0, 2, double.NaN], "hours"));

var clean = visits.WithColumn(site.Trim());
var profile = clean.Profile(); // profile[1].MissingCount is 1
var groups = clean.GroupByColumns(site);
var bySite = groups.Summarize(
    Rows.Count().As("participants"),
    hours.CountPresent().As("recorded"),
    hours.Mean(Missing.Omit).As("mean_hours"));

var firstSite = clean.TakeRows(groups.Members(0)); // rows 0, 3 and 4
var repeated = clean.GroupByColumns(site, hours).DuplicateRows(); // no repeated pairs
var latest = clean.DistinctRows(DuplicateRetention.Last, site); // rows 4 and 2
```

| site | participants | recorded | mean_hours |
| --- | ---: | ---: | ---: |
| A | 3 | 2 | 1 |
| B | 2 | 2 | 1 |

`Profile()` scans each column for missing, present and distinct present counts. It stores one key per distinct
present value. Use `DescribeColumns()` for metadata alone.

`Rows.Count()` includes everyone. `hours.CountPresent()` counts zero hours as recorded. If both B durations
are missing, B still has two participants. Its recorded count is zero and its mean is missing. Calling
`clean.DropMissing(hours)` before grouping would remove B and reduce the participant count at A.

`Mean()` propagates missing entries. `Mean(Missing.Omit)` uses the present entries. Both reject category codes.
The default names are `count`, `hours_present` and `hours_mean`. Use `As` to give each output a unique name.

For `decimal` and `NaValue<decimal>` inputs, the result is `NaValue<decimal>`. The calculation uses the ordinary
decimal mean's rounding and throws on overflow. Other numbers give a `double` with NaN for a missing mean.
`Mean` and `ConvertChecked` require numeric types. A `char` column can serve as a group key. To work with
its UTF-16 code units as numbers, use an explicit calculation such as `code.Map("unit", c => (int)c)`.

`GroupByColumns` records membership once. Reuse it for more summaries or apply a group's `RowSelection` to
another array in the same row order. Keep the original values and metadata stable while using the groups.
Call `Snapshot()` before grouping if the source may change. Each key uses the column's equality rules.
Missing keys match each other. The summary keeps the first spelling and order of observed keys. Unused
categories remain in the metadata without adding rows. An empty input gives an empty summary.

`HasDuplicates` tests whether any key repeats. `DuplicateRows()` selects all occurrences of repeated keys in
input order. `DistinctRows` keeps the first or last row per key, in the order the keys first appeared.
Here `Last` assumes that visits arrived in time order.

For a separate report, suppose a scheduling rule assigns three hours to anyone without a recorded duration.
Apply the rule to a new frame so that it cannot affect the means above.

```csharp
var whole = Col.Named<int>("whole_hours");
var report = clean
    .WithColumn(site.Recode(new Dictionary<string, string> { ["A"] = "Alpha" }))
    .WithColumn(hours.FillMissing(3.0))
    .WithColumn(hours.ConvertChecked(whole))
    .SortRows(whole.Descending(MissingPlacement.Last));
// whole_hours = 3, 2, 2, 0, 0
```

`Trim` and `Recode` leave missing values alone. They translate category keys and value labels, including unused
levels. A merged level keeps its first position. Merging two labeled keys raises an error. A missing value
keeps its own label even when a category comparer treats it as equal to a present value. `Recode` copies
the mapping and applies each replacement once. `FillMissing` requires a present value and, for categories,
a declared level. `ConvertChecked` can round or truncate. It rejects overflow and a missing value the target
cannot store. The converted column has no categories or labels.

Pass sort keys in priority order. Each key needs a direction and a missing placement. `SortRows` respects
declared category order and keeps tied rows in their input order. Text uses ordinal order by default.
For [custom category sets](#custom-category-equality), supply the comparer so that grouping, sorting, profiles
and recoding can match the same values.

### Put numbers in bins

A bin is an interval, such as the ages from 15 to 24. `Bin` replaces each number with the name of its bin. You give the
edges and say which side of each bin is closed, which means that the edge on that side belongs to the bin. With
`ClosedSide.Left`, a person of 25 is in the band that starts at 25.

```csharp
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

var age = Col.Named<NaInt<int>>("age");
var ageBand = Col.Named<NaValue<string>>("age_band");
ReadOnlyDataFrame survey = [ReadOnlySeries.Create(new NaInt<int>[] { 14, 15, 24, 25, null }, "age")];

var bands = NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left, openEnds: true);
var banded = survey.WithColumn(age.Bin(ageBand, bands));
// age_band = below 15, 15–24, 15–24, 25–34, NA
```

A missing number stays missing. Without `openEnds`, the age of 14 throws `InvalidOperationException` with the row, the
column and the value. The outer edges follow the same rule as the others, so without open ends 35 is outside these bins.

The result has the bins as [ordered categories](#categories), including those with no rows. `NumericBins` holds the edges
and no data. To give new data the same categories, keep the bins and use them again.

Choose the method by what the names should say.

| Method | Edges 15, 25, 35 closed on the left | Closed on the right |
| --- | --- | --- |
| `FromWholeNumbers` | 15–24, 25–34 | 16–25, 26–35 |
| `FromEdges` | 15 to under 25, 25 to under 35 | over 15 to 25, over 25 to 35 |

The names from `FromWholeNumbers` leave no place for an age of 24.5, so its bins refuse a number with a fraction.
`WithNames` replaces the names, from the lowest bin to the highest.

Integers are compared with the edges exactly, even those too large for a `double`. A `decimal` is compared with the edge
as you wrote it, so 0.1 equals an edge of 0.1. A whole edge is exact for every type. A `double` column holds rounded
numbers, and `0.1 + 0.2` is slightly above an edge of 0.3.

To choose the edges so that the groups are about equal in size, use
[`QuantileBins`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#groups-of-about-equal-size)
of Statistics. The [example of age bands](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/AgeBands)
does both in C# and F#.

### Summarize a column by group

At each site, the participants with a recorded duration spent two hours in total. The shortest visit lasted zero
hours and the longest lasted two. Use the same groups for all four calculations.

```csharp
var durations = groups.Summarize(
    hours.Sum(Missing.Omit),
    hours.Min(Missing.Omit),
    hours.Max(Missing.Omit),
    hours.CountDistinct(Missing.Omit));
var totals = durations.Column<double>("hours_sum"); // 2, 2
```

Each summary propagates missing values by default. With `Missing.Omit`, it uses only present values. A group with no
present values has a missing result in all four columns. Use `CountPresent()` if you need a zero for that group.

| Calculation | Default name | Result |
| --- | --- | --- |
| `Sum()` | `hours_sum` | `double` for floating-point numbers, `NaInt<long>` for integers, `NaValue<decimal>` for decimals |
| `Min()`, `Max()` | `hours_min`, `hours_max` | Original type, categories and labels |
| `CountDistinct()` | `hours_distinct` | `NaInt<int>`, with the same rules for matching values as `Profile()` |

Integer and decimal sums check each conversion and addition in input order. An integer input or running total must
fit in a signed 64-bit integer and stay below `long.MaxValue`, which represents NA. A larger `ulong` or a total
equal to that reserved value throws `OverflowException`. The sum and mean reject categorical columns.

Minima and maxima work for numbers, dates, text and ordered categories. Text uses ordinal order by default.
Ordered categories follow their declared order. Ties keep the first observation. Unordered categories raise an error.

To define a summary, give the column a result name and a function. This example also uses
[Axiotypic.Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#summaries-by-group)
to reproduce the sum and compute the median.

```csharp
var comparison = groups.Summarize(
    hours.Sum(Missing.Omit),
    hours.Summarize("total", values => Stats.SumChecked<double>(values), Missing.Omit),
    hours.Median(Missing.Omit));
```

The function gets a read-only span of present values in input order. The span lasts for one call. The library skips
the call when the group has no present values or a missing value propagates. Choose a result type that can hold a
missing value, such as `double` or `NaInt<int>`, if this can happen. Otherwise a missing result raises
`InvalidOperationException`. A custom calculation returns a new column without category metadata or labels.
See the [F# example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.FSharp/README.md#summarize-a-column-by-group).

### Combine and reshape frames

Two score files list the same visits in different orders. A site table gives the fee for each visit.
The [C# and F# programs](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/CombineVisits)
show the inputs and output. Joins, appends and pivots copy values and metadata. Each input needs unique,
nonblank column names. Names are case-sensitive.

```csharp
var stage = Col.Named<string>("stage");
var score = Col.Named<double>("score");
var visits = before.AppendRows(after).PivotWider(stage, score, maxColumns: 4);
var joined = visits.JoinWithPositions(fees, Col.Named<string>("site"), Col.Named<string>("code"),
    JoinKind.Left, JoinRelationship.ManyToOne, maxRows: 3);
var scores = joined.Frame.PivotLonger("stage", "score", Col.Named<double>("before"), Col.Named<double>("after"));
```

```fsharp
let stage = Col.Named<string>("stage")
let score = Col.Named<float>("score")
let visits = before.AppendRows(after).PivotWider(stage, score, maxColumns = 4)
let joined =
    visits.JoinWithPositions(fees, Col.Named<string>("site"), Col.Named<string>("code"),
                             JoinKind.Left, JoinRelationship.ManyToOne, maxRows = 3)
let scores =
    joined.Frame.PivotLonger("stage", "score", Col.Named<float>("before"), Col.Named<float>("after"))
```

`AppendRows` keeps the first frame's column order. The second frame can list those columns in any order.
Their names, element types, value labels and category sets must agree, including unused levels, comparison
rules and any declared order. If one set lists a missing value, the other must list it too, even when a custom
comparer equates it with a present value. Select the same subset on both frames to append just those columns.

**Choose the relationship.** Each visit has a site, and several visits can share a site. A second fee row for
site A would count both its visits twice. `ManyToOne` rejects that duplicate, even if the site has no visits.

| Relationship | Which present keys must be unique? |
| --- | --- |
| `OneToOne` | Both sides |
| `ManyToOne` | Right only |
| `OneToMany` | Left only |
| `ManyToMany` | Neither side. Each matching pair gets a row. |

Keys must have the same type and comparison rules. Missing keys never match and do not count as duplicates.
The join counts all output rows against `maxRows` before allocating the result.

| Kind | Rows in output order |
| --- | --- |
| `JoinKind.Inner` | Matching pairs in left order, then right order within each left row |
| `JoinKind.Left` | The same pairs, with each unmatched left row once in its original place |
| `JoinKind.Full` | The left join rows, then each unmatched right row once in right input order |
| `JoinKind.Right` | Each right row in order, once per matching left row in left order or once on its own if unmatched |

The result keeps the left frame name and columns, followed by the right non-key columns.
Resolve any name collision with `RenameColumn` or `DropColumns`.

`Join` returns the frame alone. `JoinWithPositions` also gives zero-based `LeftRows` and `RightRows`.
In the example, the right positions are 0, -1 and 0. The middle visit had no fee row. A nonnegative
position with a missing fee means that the site supplied a row but left the fee blank.

**Check coverage before joining.** Consider a visit file with sites A and B and a fee file with sites B and C.
The amount for B is blank. Which visit lacks a fee record, and which fee record has no visit?

```csharp
ReadOnlyDataFrame twoVisits = [ReadOnlySeries.Create(["A", "B"], "site")];
ReadOnlyDataFrame siteFees =
[
    ReadOnlySeries.Create(["B", "C"], "code"),
    ReadOnlySeries.Create([double.NaN, 5], "amount"),
];
var site = Col.Named<string>("site");
var code = Col.Named<string>("code");
var check = twoVisits.ReconcileKeys(siteFees, site, code, JoinRelationship.ManyToOne);
var needsFee = twoVisits.TakeRows(check.LeftOnly); // A
var unusedFees = siteFees.TakeRows(check.RightOnly); // C
```

`ReconcileKeys` reads only key values. B has a record, so it matches even though its amount is missing.
`MatchedLeft.Indices` contains 1 and `MatchedRight.Indices` contains 0. Each selection owns its positions.
Use `check.LeftOnly.Apply(recordNumbers)` to find the original visit record numbers.

`PairCount` is the number of rows an inner join would return. Two visits to B and two fee records for B
give four pairs under `ManyToMany`. Each matched selection still lists its two rows just once. The count
uses a 64-bit integer and needs no `maxRows` because the method never builds the pairs.

**Do not pair the matched selections by position.** For left keys A, B and right keys B, A, both selections
contain 0, 1. The pairs are (0, 1) and (1, 0). Use `JoinWithPositions` for pairs. To require an exact
one-to-one match, choose `OneToOne` and check that `LeftOnly.Count` and `RightOnly.Count` are both zero.

**Keep both files in one table.** A full join needs no prior call to `ReconcileKeys`.

```csharp
var full = twoVisits.JoinWithPositions(siteFees, site, code,
    JoinKind.Full, JoinRelationship.ManyToOne, maxRows: 3);
```

| site | amount | LeftRows | RightRows |
| --- | ---: | ---: | ---: |
| A | NaN | 0 | -1 |
| B | NaN | 1 | 0 |
| C | 5 | -1 | 1 |

A has no fee record. B has a fee record at position 0. C has no visit, so its site comes from the fee file.
A position of -1 marks the absent side. Exclude it before passing positions to a `RowSelection`.

**Keep every fee record.** Use a right join to follow the fee file and omit visits that have no fee record.

```csharp
var byFee = twoVisits.JoinWithPositions(siteFees, site, code,
    JoinKind.Right, JoinRelationship.ManyToOne, maxRows: 2);
```

The result lists B and C. `LeftRows` holds 1, -1 and `RightRows` holds 0, 1. B still has a fee record at
position 0. If two visits match B, both appear in visit order before C. Allow three rows in that case.
`ManyToOne` still requires the fee file to have at most one row per present site.

A match keeps the left spelling. For a right-only row the join copies each right key part into the
corresponding left key column, even when another part is missing. Only when the join copies right keys
must the two columns in each pair also agree on categories, unused levels, order and labels as for `AppendRows`.

**Match a visit within a site.** Return to the three visits in the score files. Site A reports a region for
visit 101. Site B can also have a visit 101. Use both columns so that only the visit at A gets its region.

```csharp
using Axiotypic;

var visit = Col.Named<int>("visit");
var coverage = visits.ReconcileKeys(reports, [(site, code), (visit, visit)], JoinRelationship.ManyToOne);
var regions = reports.WithColumn(Col.Named<string>("region").AllowMissing());
var result = visits.JoinWithPositions(regions, [(site, code), (visit, visit)],
    JoinKind.Left, JoinRelationship.ManyToOne, maxRows: 3);
var region = result.Frame.Column<NaValue<string>>("region");
```

```fsharp
open Axiotypic

let site = Col.Named<string>("site")
let code = Col.Named<string>("code")
let visit = Col.Named<int>("visit")
let regions = reports.WithColumn(Col.Named<string>("region").AllowMissing())
let keys: struct (ColumnRef * ColumnRef) array = [| struct (site, code); struct (visit, visit) |]
let coverage = visits.ReconcileKeys(reports, keys, JoinRelationship.ManyToOne)
let result = visits.JoinWithPositions(regions, keys, JoinKind.Left, JoinRelationship.ManyToOne, maxRows = 3)
let region = result.Frame.Column<NaValue<string>>("region")
```

Pass one or more pairs to `ReconcileKeys`, `Join` or `JoinWithPositions`. Each column can appear once on its side.
The two columns in a pair must agree on type and comparison rules. Different pairs can use different types.
All three methods check every pair before reading values. They test uniqueness on the whole key. A missing part
prevents a match and excludes the row from the uniqueness check. A join keeps the left keys and omits the right keys.

**Prepare for a missing match.** Joins keep the original column types. Left and full joins leave gaps in
right non-key columns for unmatched left rows. Right and full joins leave gaps in left non-key columns for
unmatched right rows. Plain text, whole numbers and Booleans work when the column has no gap. Use `WithColumn`
with `AllowMissing()` on each column that needs it. Check `region[i].IsNa` before reading the text in `region[i].Value`.

`AllowMissing()` copies values, levels, their order and comparison rules, and value labels. Integers and `DateTime64`
become `NaInt<T>`. The conversion rejects the maximum value, reserved for NA, even in an unused level or label key.
Text, characters, Booleans, decimals, `DateOnly`, `DateTime` and `DateTimeOffset` become `NaValue<T>`.
Null text becomes NA. Columns that already allow NA or NaN keep their type.

**Choose the observations.** `PivotWider` uses all columns except the name and value as identifiers.
It gives one row per identifier combination and one value column per observed name, both in first appearance
order. Name categories determine which spellings match. The first spelling supplies the heading. A blank
heading or a collision with an identifier fails. With no identifiers, a nonempty input gives one row.
Both `maxColumns` and the optional `maxCells` include identifiers. Set a cell limit for a sparse input.

Two observations for the same identifier and name fail unless you specify how to combine them. For
additive quantities, pass `combine: (a, b) => a + b` in C# or `combine = fun a b -> a + b` in F#.
The function combines values in input order, including NA. For a group mean, use `GroupByColumns` and
`Summarize` before widening. Averaging successive pairs would give later observations more weight.

`PivotLonger` repeats identifiers for each selected column in turn, then moves to the next row. Selected columns
must agree on type, categories and labels. The result includes missing observations.

Gaps in a wide frame or a join need a type that accepts NA or NaN, such as `NaValue<decimal>`, `NaInt<int>` or
`double`. Keep a separate presence indicator if you need to distinguish an absent observation from a recorded NA.

### Join each visit to the latest earlier reading

`JoinAsOf` matches each visit to the most recent reading that existed at the time of the visit. Other libraries call
this an as-of join. A reading from the future or from another participant never enters the result.

```csharp
using Axiotypic;
using Axiotypic.DataFrames;

var participant = Col.Named<string>("participant");
var visited = Col.Named<DateTimeOffset>("visited");
var measured = Col.Named<DateTimeOffset>("measured");
DateTimeOffset At(int minute) => new(2024, 2, 29, 9, minute, 0, TimeSpan.Zero);

ReadOnlyDataFrame clinic =
[
    ReadOnlySeries.Create(["A", "B", "A", "C"], "participant"),
    ReadOnlySeries.Create([At(4), At(5), At(6), At(6)], "visited")
];
ReadOnlyDataFrame readings =
[
    ReadOnlySeries.Create(["A", "B", "A", "A"], "participant"),
    ReadOnlySeries.Create([At(1), At(4), At(6), At(6)], "measured"),
    ReadOnlySeries.Create([98.0, 85, 97, 96], "pressure")
];

var latest = clinic.JoinAsOf(readings.WithColumn(measured.AllowMissing()),
    (visited, Col.Named<NaValue<DateTimeOffset>>("measured")), [(participant, participant)],
    ExactTimes.Include, maxAge: TimeSpan.FromMinutes(3), maxRows: 4);
var pressure = latest.Frame.Column<double>("pressure"); // 98, 85, 96, NaN
var rows = latest.RightRows;                            // 0, 1, 3, -1
```

```fsharp
open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let participant = Col.Named<string>("participant")
let visited = Col.Named<DateTimeOffset>("visited")
let measured = Col.Named<DateTimeOffset>("measured")
let at minute = DateTimeOffset(2024, 2, 29, 9, minute, 0, TimeSpan.Zero)

let clinic =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "C" |], "participant"),
        ReadOnlySeries.Create([| at 4; at 5; at 6; at 6 |], "visited")
    )
let readings =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "A" |], "participant"),
        ReadOnlySeries.Create([| at 1; at 4; at 6; at 6 |], "measured"),
        ReadOnlySeries.Create([| 98.; 85.; 97.; 96. |], "pressure")
    )

let latest =
    clinic.JoinAsOf(
        readings |> Frame.withColumn (measured.AllowMissing()),
        (visited, Col.Named<NaValue<DateTimeOffset>>("measured")),
        [| participant, participant |],
        ExactTimes.Include,
        TimeSpan.FromMinutes 3.,
        4
    )
let pressure = latest.Frame.Column<float>("pressure") // 98, 85, 96, nan
```

- **Every visit stays once,** in its original order. A visit with no reading has right position -1. Several visits can
  use the same reading.
- **The age limit.** A reading of exactly `maxAge` still matches. `TimeSpan.MaxValue` sets no limit.
- **The same instant.** `ExactTimes.Include` accepts a reading taken at the time of the visit. `ExactTimes.Exclude`
  looks for an earlier one. Times compare as instants, so the offsets can differ.
- **Ties.** If several readings share the latest instant, the last one in input order matches, as for A at minute 6
  above. To find such readings first, use `readings.GroupByColumns(participant, measured).DuplicateRows()`.
- **Order.** Sort each participant's rows by time on both sides. Participants can alternate. If times go back, the join
  throws `ArgumentException` and names the side and both rows.
- **Groups.** Give one pair of columns for each part of the key. An empty array puts all rows on one timeline. A row
  with a missing time or key part never matches.
- **Gaps.** If any visit has no reading, every non-key column from the readings must be able to store a gap, including
  the time. Call `AllowMissing()` first, as above.
- **Missing measurements.** The latest reading matches even if its measurement is missing. Its position tells it apart
  from a visit with no reading. To use an earlier reading instead, drop those rows before joining.
- **The row limit.** The result has one row for each visit, so `maxRows` must be at least the number of visits.

## Categories

A series with a nonempty category set is categorical. Each element is one of the categories or is missing. A missing
element is NA, or NaN in a floating-point series, and the set need not list it. Any other value throws
`NumericsArgumentException`.

A set made with `CategorySet.CreateOrdered`, `ReadOnlyCategorySet.CreateOrdered` or `ordered: true` keeps the
order in which the categories were given, from lowest to highest. `IsOrdered` is then true. The series is
ordinal (`IsOrdinal`) when the set is nonempty. For example, the order 50, 10, 90 puts 10 in the middle.

```csharp
var stages = CategorySet.CreateOrdered("not_yet", "emerging", "achieved");
var series = Series.Create(["emerging", "achieved", "not_yet", "emerging"], "stage", stages);

series.CategoryMedian();        // "emerging"
series.CategoryMax();           // "achieved"
series.CategoryCounts();        // [1, 2, 1]
series.CategoryCodes();         // [1, 2, 0, 1]
bool comesFirst = stages.Compare("not_yet", "achieved") < 0; // true
```

Only an ordered set has positions. `IndexOf`, the indexer and `Compare` throw `InvalidOperationException` for an
unordered set. An ordered set refuses a category listed twice, null and a missing value. `Add` makes the new
category the highest, and removing a category moves the higher ones down. A collection expression gives an
unordered set, as does a constructor that takes only a plain sequence. A set or view made over an ordered category
set, of this library or another, shares its order. To copy an ordered read-only set, call `ToCategorySet`, because
the `CategorySet<T>` constructor reads it as a plain sequence.

`CategoryMin`, `CategoryMax`, `CategoryMedian` and `CategoryQuantile` need ordered categories. A quantile is the
lowest category whose cumulative share of the elements reaches the probability, which is `QuantileMethod.InvertedCdf`
applied to the positions. The result is always a category: the median of an even-sized sample is the lower of its two
middle categories, where the numeric `Median` of the codes 10 and 50 would be 30. Recoding the categories in the
same order gives the same answers. One missing element makes each of these statistics missing, and an empty series
throws `EmptySequenceException`.

`CategoryCodes` gives the position of each element's category, and NA for a missing element. `CategoryCounts` counts
the elements in the order the set lists its categories. It skips missing elements unless an unordered set
explicitly lists the missing value. Even if a comparer treats NaN as equal to zero, NaN has no rank
and does not count toward zero. Counts and copies preserve the comparers of the built-in hash,
frozen and sorted sets, including immutable sets. A sorted set's iteration order does not make it ordinal.
`Median`, `Quantile` and the other numeric statistics ignore categories. The one exception is `CorrelationRatio`. It
uses the categories of the groups, and ignores those of the numbers.

### Custom category equality

If you own a custom set, implement `ICategorySetComparerProvider<T>` and expose its
`IEqualityComparer<T>` through `Comparer`. Otherwise, pass the comparer when wrapping the set with
`CategorySet.Create` or `ReadOnlyCategorySet.Create`.

```csharp
var source = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "low", "high" };
var view = new System.Collections.ObjectModel.ReadOnlySet<string>(source);
var levels = ReadOnlyCategorySet.Create(view, source.Comparer);
var copy = levels.ToCategorySet();
source.Clear();
bool added = copy.Add("LOW"); // false, because the copy already contains "low"
```

The comparer must agree with the set and work independently of its contents. Copies share the comparer and store their
own categories. Series views and copies retain ordering and comparer rules even when the category set is empty. Ordered
copies keep their positions. Without a supplied or recognized comparer, a copy uses default equality. If the copy
would merge distinct categories, it throws `InvalidOperationException`.

If a set hides its comparer, `CategoryCounts` may need to search the set for each new string instance.
Two strings with the same spelling can refer to different categories. Supply the comparer to avoid these searches.

### Stable category positions

Use `CategoryLookup<T>` to snapshot a key order for later observations. The supplied order must include each category
exactly once and preserve the declared order of an ordinal set. A lookup rejects missing keys. An unordered set can list
a missing category for counting, but a lookup rejects such a set with an `ArgumentException` on `categories`, even if
the supplied order omits that category. It uses the source equality or sorted comparer and rejects sets with unknown
membership rules. For an opaque set supply its comparer when creating the category set. The keys and comparer must
continue to behave consistently after the snapshot.

```csharp
var keys = CategorySet.Create(new HashSet<string>(["B", "A"], StringComparer.OrdinalIgnoreCase));
var lookup = new CategoryLookup<string>(keys, ["A", "B"]);
keys.Clear();
int position = lookup.IndexOf("b"); // 1
```

`IndexOf` returns −1 for missing and unknown values. Use `CategorySet.IsMissing(value)` to distinguish
the two cases. The [Modeling builder](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/build-a-design.html)
uses this distinction to preserve missing rows and reject previously unseen levels.

## Tensor spans

A series exposes its storage through `AsTensorSpan()` and `AsReadOnlyTensorSpan()`. Supply lengths and strides
to select a view. Strides count elements. An empty series gives a rank-one view of length zero and can be
shaped, for example, as `[0, 2]`. A null series gives the default tensor span (rank zero).

```csharp
using System.Numerics.Tensors;
using Axiotypic.DataFrames;

var data = Series.Create([1d, 10d, 3d, 20d, 5d, 30d]);
var x = data.AsReadOnlyTensorSpan([3], [2]);     // 1, 3, 5
var table = data.AsReadOnlyTensorSpan([3, 2]);   // three rows and two columns
```

`Series.Create` and `ReadOnlySeries.Create` copy a rank-one tensor. The statistics in
[Axiotypic.Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#tensor-spans)
read a view without copying it, and `Fill` and distribution `Sample` write to one.

## Lags, changes and rolling statistics

**A series has no group boundaries.** A lag on a whole column can give one participant another's score.
Sorting by participant still leaves that error at the first visit of each new participant.
[Group the visits](#compare-visits-within-each-participant) before comparing them.

`Lag`, `Difference` and `RelativeChange` compare each row with an earlier one. `RollingVariance` and
`RollingCorrelation` cover each row and the ones just before it. The two rolling statistics come from
`Axiotypic.Statistics`, and the rest from this package. All of them keep the length and name of the series and
mark the first values, which are undefined, as missing. They drop categories and value labels. After a lag of category
codes, attach them again with `WithCategories` and `WithValueLabels`.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics; // for RollingVariance

var income = Series.Create([10.0, 11, 22, 22], "income");
var last = income.Lag(1);                   // NaN, 10, 11, 22
var change = income.Difference(1);          // NaN, 1, 11, 0
var growth = income.RelativeChange(1);      // NaN, 0.1, 1, 0
var variance = income.RollingVariance(2);   // NaN, 0.5, 60.5, 0

var exact = Series.Create([10m, 11m]);
var converted = exact.Difference<decimal, double>(1);   // NaN, 1

double[] values = [10, 11, 22, 22];
var results = new double[4];                            // yours to use again, so the call allocates nothing
Stats.RollingVariance(values, 2, results);     // NaN, 0.5, 60.5, 0
```

```fsharp
let income = Series.Create([| 10.0; 11.0; 22.0; 22.0 |], "income")
let growth = income.RelativeChange<float> 1        // nan, 0.1, 1, 0
let variance = income.RollingVariance<float> 2     // nan, 0.5, 60.5, 0

let results = Array.zeroCreate<float> 4            // yours to use again, so the call allocates nothing
Stats.RollingVariance(ReadOnlySpan [| 10.0; 11.0; 22.0; 22.0 |], 2, Span results)
```

- **Rows, not dates.** A lag counts rows. Give every period a row first, as [Resampling](#resampling) shows, or a lag of
  one row can skip a month.
- **Percentage changes.** `RelativeChange` gives a fraction, so 0.1 is a rise of 10%. A change from zero is infinite, or
  NaN if both values are zero. A change from an infinite value to a finite one is -1. A change to or from a missing
  value is missing, and no gap is filled. The values can be outside the range of a `double`, as those of `Decimal128`
  and `BigInteger` can. Your own number type must always convert to `double`. If it holds fractions, or does not convert
  to `BigInteger` as well, its finite values and the differences between them must be zero or in the normal range of a
  `double`.
- **`decimal` and plain integers.** They cannot hold the missing first values, so a lag or a difference throws
  `OverflowException`. Name a result type that can: `double` for `decimal`, and `double` or `NaInt<int>` for integers. An
  integer result drops the fraction of each value first, so the change from 10.95 to 11.05 would be 1. A relative change
  needs a floating-point result.
- **`float` and `Half` results.** A difference or relative change is rounded once, from its exact value. The exception
  is a number type of your own that holds fractions or does not convert to `BigInteger`. Its change can be rounded to
  `double` first, so the result can be one unit in the last place away.
- **F#.** Name the type of the values, as above, so that the compiler can choose between the two forms of a method.
- **Rolling windows.** Only complete windows have a result. This matches pandas and differs from `MovingAverage.Simple`,
  which leaves the incomplete windows out and so returns a shorter array. A missing value makes each window that
  holds it NaN. Each window is computed afresh, so the time grows with the length times the window.
- **Rolling windows of a span.** `Stats.RollingVariance` and `RollingCorrelation` write to a span of yours,
  whose type sets that of the results. It needs one element for each value, and may be the input itself.

### Compare visits within each participant

Sort by visit date first. `GroupByColumns` keeps the input order within each group, even when participants alternate.
A lag of one refers to that participant's previous visit, even if the score at that visit is missing. Rows with a
missing participant key form one group.

Here the visits are already in date order for each participant. The whole column gives participant 2 a previous
score of 11 at their first visit. The grouped lag leaves that score missing.

```csharp
using Axiotypic.DataFrames;

var participant = Col.Named<int>("participant");
var score = Col.Named<double>("score");
var visits = ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create([1, 1, 2, 2], "participant"),
    ReadOnlySeries.Create([10.0, 11, 50, 52], "score"));

var across = visits.Column(score).Lag(1); // Wrong for visits: NaN, 10, 11, 50
var groups = visits.GroupByColumns(participant);
var compared = visits
    .WithColumn(groups.Lag(score, 1))
    .WithColumn(groups.Difference(score, 1))
    .WithColumn(groups.Rank(score))
    .WithColumn(groups.Mean(score, Missing.Omit));
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let participant = Col.Named<int>("participant")
let score = Col.Named<float>("score")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 1; 1; 2; 2 |], "participant"),
        ReadOnlySeries.Create([| 10.; 11.; 50.; 52. |], "score")
    )

let across = visits.Column(score).Lag<float> 1 // Wrong for visits: nan, 10, 11, 50
let groups = visits |> Frame.groupByColumns [ participant ]
let compared =
    visits
    |> Frame.withSeries (groups.Lag<float>(score, 1))
    |> Frame.withSeries (groups.Difference<float>(score, 1))
    |> Frame.withSeries (groups.Rank(score))
    |> Frame.withSeries (groups.Mean(score, Missing.Omit))
```

| participant | score | score_lag | score_difference | score_rank | score_mean |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 10 | NaN | NaN | 1 | 10.5 |
| 1 | 11 | 10 | 1 | 2 | 10.5 |
| 2 | 50 | NaN | NaN | 1 | 51 |
| 2 | 52 | 50 | 2 | 2 | 51 |

Each call returns a named series in the original row order. Use `WithName` to keep several lags, for example
`groups.Lag(score, 2).WithName("two_visits_back")`. A group with two or fewer visits then has only missing lags.
The series rules for result types apply within groups too. For a decimal fee, use
`groups.Difference<decimal, double>(fee, 1)` in C# or `groups.Difference<decimal, float>(fee, 1)` in F#.

`Rank` starts at one in each group and uses the same order as `SortRows`. Ties share their average rank. Scores
`[5, 5, NaN, 7]` give ranks `[1.5, 1.5, NaN, 3]`. The missing score takes no place in the order.

`Mean` uses the [grouped mean rules](#clean-and-group-rows). By default, a missing score makes the mean missing
for every visit in that group. `Missing.Omit` averages the present scores and gives that mean to every visit,
even one without a score. If no score is present, the mean stays missing.

### Count recent readings

`RollingCountPresent` counts the recorded values in each participant's last few visits, including the current one. Here
the visits of three participants alternate, and some have no recorded hours. The window covers three visits.

```csharp
using Axiotypic.DataFrames;

const double Gap = double.NaN;
var participant = Col.Named<string>("participant");
var hours = Col.Named<double>("hours");
var visits = ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create(["A", "B", "A", "C", "B", "A", "A", "B", "C"], "participant"),
    ReadOnlySeries.Create([2, 10, Gap, Gap, 12, 4, 8, Gap, Gap], "hours"));

var groups = visits.GroupByColumns(participant);
var recent = groups.RollingCountPresent(hours, window: 3); // 1, 1, 1, 0, 2, 2, 2, 2, 0
var report = visits.WithColumn(recent);                    // adds hours_rolling_present
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let participant = Col.Named<string>("participant")
let hours = Col.Named<float>("hours")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "C"; "B"; "A"; "A"; "B"; "C" |], "participant"),
        ReadOnlySeries.Create([| 2.; 10.; nan; nan; 12.; 4.; 8.; nan; nan |], "hours")
    )

let groups = visits |> Frame.groupByColumns [ participant ]
let recent = groups.RollingCountPresent(hours, 3) // 1, 1, 1, 0, 2, 2, 2, 2, 0
let report = visits |> Frame.withSeries recent // adds hours_rolling_present
```

A records 2, a gap, 4 and 8. At the last of these visits the window holds the gap, 4 and 8, so the count is 2.

- **The window.** It covers the current row and up to `window - 1` earlier rows of the same participant. A gap takes up
  a row. The first visits use the rows available. A window of one shows whether each visit has a value, and one longer
  than the group counts every value so far.
- **Rows, not dates.** Sort by date before grouping. Visits a day apart and a year apart count the same.
- **Zero.** A window with no recorded values has a count of zero, so the result is never missing. A recorded zero is a
  value and is counted.
- **Types.** The column can have any type, including text and categories. The counts are `int`.
- **Missing participants.** As with the [running total](#total-the-readings-so-far), people who have no identifier can
  share a group and therefore a window. Call `visits.DropMissing(participant)` before grouping to leave them out.

### Sum and average recent readings

`RollingSum` and `RollingMean` use the same windows. Say how many recorded values a window needs. With fewer, the result
is missing. These examples continue with the visits and groups above, and need two recorded values in three visits.

```csharp
var sums = groups.RollingSum(hours, window: 3, minimumPresent: 2);   // NaN, NaN, NaN, NaN, 22, 6, 12, 22, NaN
var means = groups.RollingMean(hours, window: 3, minimumPresent: 2); // NaN, NaN, NaN, NaN, 11, 3, 6, 11, NaN
var summary = visits.WithColumn(sums).WithColumn(means); // adds hours_rolling_sum and hours_rolling_mean
```

```fsharp
let sums = groups.RollingSum(hours, 3, 2) // nan, nan, nan, nan, 22, 6, 12, 22, nan
let means = groups.RollingMean(hours, 3, 2) // nan, nan, nan, nan, 11, 3, 6, 11, nan
let summary = visits |> Frame.withSeries sums |> Frame.withSeries means // adds hours_rolling_sum and hours_rolling_mean
```

A's first reading of 2 has left the window by the time A records 8, so that sum is 4 + 8 and the mean is 6.

- **The minimum.** It is from one to the window. The mean divides by the number of recorded values, not by the window. To
  require a value at every visit, pass the window as the minimum. The first rows of each group are then missing too.
- **Result types.** They are those of the [grouped sum and mean](#summarize-a-column-by-group), with the same checks.
  Integers give a `NaInt<long>` sum and a `double` mean, and decimals give `NaValue<decimal>` for both. Categorical
  columns are rejected.
- **Overflow.** Integer and decimal sums check each addition, in input order, and throw `OverflowException` if one does
  not fit. For integers, `long.MaxValue` does not fit either, because it represents NA. A window of `long.MaxValue - 1`,
  2 and -2 therefore throws at the second value, although its total would fit. A decimal mean adds its values first,
  with the same check. A window with too few values is not calculated, so it cannot throw. A floating-point sum becomes
  infinite instead.
- **Large values.** Each window is calculated afresh, so a very large or infinite value has no effect after it leaves.
  The time therefore grows with the window, up to the size of the group. To total every visit so far, use
  [`RunningTotal`](#total-the-readings-so-far).

### Total the readings so far

`RunningTotal` adds up each participant's readings from their first visit to the current one. Here the visits of three
participants alternate, and some have no recorded hours.

```csharp
using Axiotypic.DataFrames;

const double Gap = double.NaN;
var participant = Col.Named<string>("participant");
var hours = Col.Named<double>("hours");
var visits = ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create(["A", "B", "A", "C", "B", "A", "A", "B", "C"], "participant"),
    ReadOnlySeries.Create([2, Gap, Gap, Gap, 10, Gap, 5, Gap, Gap], "hours"));

var groups = visits.GroupByColumns(participant);
var strict = groups.RunningTotal(hours);              // 2, then NaN on every other row
var known = groups.RunningTotal(hours, Missing.Omit); // 2, NaN, NaN, NaN, 10, NaN, 7, NaN, NaN
var report = visits.WithColumn(known);                // adds hours_running_total
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let participant = Col.Named<string>("participant")
let hours = Col.Named<float>("hours")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "C"; "B"; "A"; "A"; "B"; "C" |], "participant"),
        ReadOnlySeries.Create([| 2.; nan; nan; nan; 10.; nan; 5.; nan; nan |], "hours")
    )

let groups = visits |> Frame.groupByColumns [ participant ]
let strict = groups.RunningTotal(hours) // 2, then nan on every other row
let known = groups.RunningTotal(hours, Missing.Omit) // 2, nan, nan, nan, 10, nan, 7, nan, nan
let report = visits |> Frame.withSeries known // adds hours_running_total
```

- **Missing values.** By default, the first gap makes the participant's total missing from then on. With `Missing.Omit`,
  only the row of the gap is missing, and the total resumes at the next recorded value. A recorded zero is not a gap.
- **Result types.** They are those of the [grouped sum](#summarize-a-column-by-group), with the same checks. Categorical
  columns are rejected.
- **Overflow.** An integer or decimal total that does not fit throws `OverflowException`. By default, the grouped sum
  gives a missing result if the group also has a gap. A running total throws if the overflow comes before the gap, because
  those rows need a total. A floating-point total becomes infinite instead.
- **Missing participants.** Missing values match within a key column, and rows share a total only when all grouping
  columns match. Grouping by participant alone can therefore total the readings of different people who have no identifier.
  Grouping by participant and site keeps such rows apart if their sites differ. Call `visits.DropMissing(participant)`
  before grouping to leave them out.

### Fill gaps from a neighboring visit

`FillForward` copies a participant's last recorded value into the gaps after it. `FillBackward` copies the next one into
the gaps before it. These examples continue with the visits and groups above.

```csharp
var before = groups.FillForward(hours, limit: 1);  // 2, NaN, 2, NaN, 10, NaN, 5, 10, NaN
var after = groups.FillBackward(hours, limit: 1);  // 2, 10, NaN, NaN, 10, 5, 5, NaN, NaN

// The groups still read the original hours. To total the filled values, add them and group again.
var filled = visits.WithColumn(before);
var total = filled.GroupByColumns(participant)
    .RunningTotal(Col.Named<double>("hours_filled_forward"), Missing.Omit); // 2, NaN, 4, NaN, 10, NaN, 9, 20, NaN
```

```fsharp
let before = groups.FillForward(hours, 1) // 2, nan, 2, nan, 10, nan, 5, 10, nan
let after = groups.FillBackward(hours, 1) // 2, 10, nan, nan, 10, 5, 5, nan, nan

// The groups still read the original hours. To total the filled values, add them and group again.
let filled = visits |> Frame.withSeries before
let total =
    (filled |> Frame.groupByColumns [ participant ])
        .RunningTotal(Col.Named<float>("hours_filled_forward"), Missing.Omit)
// 2, nan, 4, nan, 10, nan, 9, 20, nan
```

- **The limit.** It is the number of rows to fill from each recorded value. A longer gap is filled up to the limit and
  then stays missing. A filled value does not start the limit again. Zero fills nothing, and `int.MaxValue` sets no limit.
  The limit counts rows and does not look at dates.
- **The name.** The result is a new column, `hours_filled_forward` or `hours_filled_backward`, so the original still shows
  which values were recorded. To replace the original instead, use `before.WithName("hours")`.
- **Later observations.** `FillBackward` uses a value that nobody knew at the time of the visit. Do not use it to prepare
  the inputs of a prediction.
- **Types.** Filling works for every column type and keeps it, with the categories, unused levels, comparison rules and
  labels. A column of a type that cannot hold a missing value has no gaps. If a custom category set hides its comparer,
  filling throws `ArgumentException`. [Supply the comparer](#custom-category-equality) when you create the set.
- **Missing participants.** As with a [running total](#total-the-readings-so-far), people who have no identifier can share
  a group, and then one person's reading can fill another's gap. Call `visits.DropMissing(participant)` before grouping
  to leave those rows out.

A participant with no recorded value keeps all their gaps.

## Resampling

`Resampler.Resample` groups observations into calendar periods, with weeks starting on Sunday. Supply one date or
timestamp per value in nondecreasing order. Ties retain their input order. `DateTimeOffset` and `DateTime64` use UTC periods.
`DateTime` uses the supplied wall-clock times. Local times repeat an hour when daylight saving time ends, and are then
out of order, so use `DateTimeOffset` for them. The result has `period` and `value` columns. By default it skips periods
that contain no observations. Values keep their type, and the mean of a period is the one that `Stats.Mean`
gives. An integer mean drops its fraction, so resample `double` values to keep it. For a sum or a mean, the integers
of a period are added in order. A running total that does not fit throws `OverflowException`, even if the final one
would fit, so widen narrow integers first.

For `DateOnly`, the periods start on the same days as for timestamps at midnight UTC. The `period` column holds
the first day of each period as a `DateOnly`. On a read-only frame, `Resample` accepts either a `DateOnly` or a
`DateTimeOffset` column. Resolve missing dates before resampling.

When periods are skipped, a lag of one row can skip a month. With values in January, February and April, it compares
April with February. Pass `ResamplingOptions` to give every period a row before you compare rows:

```csharp
DateTime[] dates = [new(2024, 1, 10), new(2024, 2, 20), new(2024, 4, 3)];
double[] income = [10, 20, 40];
var options = new ResamplingOptions { EmptyPeriods = EmptyPeriods.Missing, DataThrough = new(2024, 4, 15) };
var months = Resampler.Resample<double>(
    dates, income, ResamplingFrequency.Monthly, ResamplingMethod.Sum, options);
// value: 10, 20, NaN, 40
// complete: true, true, true, false
```

```fsharp
let dates = [| DateTime(2024, 1, 10); DateTime(2024, 2, 20); DateTime(2024, 4, 3) |]
let income = [| 10.0; 20.0; 40.0 |]
let options = ResamplingOptions(EmptyPeriods = EmptyPeriods.Missing, DataThrough = DateOnly(2024, 4, 15))
let months =
    Resampler.Resample<float>(
        ReadOnlySpan dates, ReadOnlySpan income, ResamplingFrequency.Monthly, ResamplingMethod.Sum, options)
```

- **Empty periods.** `EmptyPeriods.Missing` gives a period without observations NaN or NA. `EmptyPeriods.Zero` gives it
  zero, which suits a sum of payments and rarely suits a mean or a balance. A `decimal` or plain integer cannot be
  missing, so `Missing` throws `OverflowException` for one if a period is empty. Use `double` or `NaInt<T>` instead.
- **Start of the year.** `FirstMonthOfYear` moves the years and quarters. A period is known by its first day, so with 4,
  March 2024 is in the year that starts on 1 April 2023.
- **How far the data runs.** A half-finished month looks like a fall in income. `DataThrough` is the last day that the
  data covers in full. It adds a `complete` column, which is false for each period that ends after that day. With
  `Missing` or `Zero`, it also adds the empty periods up to that day. Without it, the result says nothing about
  completeness, because a last entry on 3 April can belong to a complete month.

`PeriodSequence.Create` checks for one row per period, with years starting in January. It throws `ArgumentException`
for empty input or the first row that goes back, skips or repeats a period. It accepts `DateTime`, `DateTimeOffset`
and `DateTime64`. To use a `DateOnly`, convert it with `date.ToDateTime(TimeOnly.MinValue)`.

A `DateTimeOffset` counts by the date as written, in its own offset. This differs from `Resample`, which counts in UTC.
In London, midnight on 1 May is still 30 April in UTC, so in UTC a missing April would go unseen. `DateTime64` keeps no
offset and counts in UTC, so give local dates as `DateTime` or `DateTimeOffset`.

```csharp
DateTime[] starts = [new(2024, 1, 1), new(2024, 2, 1), new(2024, 3, 1)];
var checkedMonths = PeriodSequence.Create(starts, ResamplingFrequency.Monthly);   // Count: 3
```

```fsharp
let checkedMonths = PeriodSequence.Create(ReadOnlySpan starts, ResamplingFrequency.Monthly)
```

## JSON

The [format page](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frame-json.md) describes the JSON of
a data frame for a program in any language: its properties, the text of each type, the limits and how the format can
change. This section covers what is specific to .NET.

The converters throw `JsonException` for a document that breaks a rule of the format, with two exceptions. They read a
`datetimeoffset` without an offset, as a time in the zone of the reader. In any date and time, they also read an offset
of hours alone, such as `+01`. A type or property from a newer version of the library also raises `JsonException`. There
is no option to leave out a column of an unknown type.

If the whole document is `null`, `JsonSerializer.Deserialize` returns `null` without calling the converter. If you need
a frame, check the result for `null`.

Mutable frames assign positional names to unnamed columns. Read-only frames preserve unnamed columns, including inside a
collection. JSON does not store custom comparers. For a round trip, use categories and elements that also match under
default equality.

The type-erased mutable and read-only value-label converters read the embedded `d` data-type tag,
`l` length and `v` label-to-value object. The tag and length precede values. Empty collections may omit
`v`. Each metadata property may occur only once. Read-only label collections are snapshots.

`DataFrameJsonSharedOptions.SourceGenerated`, which is also `Default`, knows only the types that
`DataFrameJsonSerializationContext` lists. For another type, such as a `NaInt<int>` or a `CategorySet<int>` on
its own, it throws `NotSupportedException`. Use `Reflected` when reflection is enabled, or add a context of
your own to a copy of the options. Both shared instances are read-only.

`JsonSerializer` writes a category set, or a label collection declared with its element type, as a plain array when it
stands alone. The array has no tag and no `ord`, so an ordered set reads back unordered, and the read-only forms cannot
be read back. To keep the order, put the set in a series or call `CategorySetJsonWriter` and `CategorySetJsonReader`.

| Tag | Element type | With `na_` |
| --- | --- | --- |
| `float64`, `float32`, `float16` | `double`, `float`, `Half` | `NaFloat<T>` |
| `int64`, `int32`, `int16`, `int8` | `long`, `int`, `short`, `sbyte` | `NaInt<T>` |
| `uint64`, `uint32`, `uint16`, `uint8` | `ulong`, `uint`, `ushort`, `byte` | `NaInt<T>` |
| `datetime64` | `DateTime64` | `NaInt<DateTime64>` |
| `decimal` | `decimal` | `NaValue<decimal>` |
| `date`, `datetime`, `datetimeoffset` | `DateOnly`, `DateTime`, `DateTimeOffset` | `NaValue<T>` |
| `bool`, `char`, `string` | `bool`, `char`, `string` | `NaValue<T>` |

**Release note.** Older readers reject files that use `date` or `na_date`. Files without these tags are unchanged.

For a bare JSON array, without a tag, call a method of `SeriesValuesJsonReader` such as `ReadNaDecimalValues` or
`ReadDateOnlyValues` on the opening bracket. Pass the expected length, or `-1` if it is unknown. These methods check the
same rules for each value.

Use a decimal-aware reader when exchanging decimals with other systems. A standalone `NaValue<decimal>` uses the
configured decimal converter. That converter and the reader for a `decimal` data point coordinate can round.

Writing throws `JsonException` for a null `string` element or category, where `NaValue<string>` is the type for missing
text. It also throws for a lone surrogate, which JSON cannot carry, in any `char`, text, label or name.

A data point is written as `{"x":1,"y":2}`. For built-in number types such as `int` and `double`, the shared options
write the array `[1,2]` instead. Neither form can be read as the other.

A coordinate that is NaN or infinite is written as `"NaN"`, `"Infinity"` or `"-Infinity"`, and exactly those three are
read back, when the serializer options allow named floating-point literals. Under strict number handling both directions
fail with `JsonException`, except that writing a `double` or `float` in the object form fails with the
`ArgumentException` of System.Text.Json. `NaInt<T>` and `NaFloat<T>` follow the same rules, as a coordinate or as a
property of another type: a value is a number and NA is `"NaN"`.

`NaValue<T>` is written as the plain value and `Trilean` as `true` or `false`. NA is `null` in both, so a nullable
`NaValue<T>?` or `Trilean?` that holds NA reads back as null. A `SeriesValue` carries its data-type tag, as in
`{"d":"int32","v":5}`, and the tag comes first. It keeps the ticks of a `DateTime` but not its kind, and writes them as
UTC, so convert a local time first. For a `DateTimeOffset` it keeps the instant and writes it with an offset of zero.

A local `DateTime` in a series is written with its offset, and it reads back as local time in the zone of the reader.
Two different times can then become equal, and the categories or value labels of a series cannot hold two equal values.
Use UTC times or `DateTimeOffset` for data that you save.

A series or a `SeriesValue` can hold `Int128`, `UInt128` and their `NaInt<T>` forms. Writing one in the tagged
format throws `NotSupportedException`, and a payload naming one of their tags fails with `JsonException`.
The typed numeric readers in `SeriesValuesJsonReader` can still read these types from a bare array.

Frame columns may share a name. The name indexer returns the first match. `Column<T>(name)` requires a unique match.
