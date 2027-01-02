# Load, prepare and model data frames

[Implementation plan](data-frames-plan.md) · [Missing decimal values](data-frames-decimal.md) ·
[MachineLearning with named data](machine-learning-api.md#named-data)

Use [frames and series](../numerics/src/Axiotypic.DataFrames/README.md#data-frames) to read typed columns, apply rules
and explain which observations an analysis used. The [Import
package](../numerics/src/Axiotypic.DataFrames.Import/README.md) reads records, database results and files with fixed
positions, and presents a frame as a reader that a database driver can save. The [guide to
sources](data-frames-sources.md) shows how to load from each database, and from Parquet, JSON Lines and Excel. The [CSV
package](../numerics/src/Axiotypic.DataFrames.Csv/README.md) uses the same schema. The [SPSS
package](../numerics/src/Axiotypic.DataFrames.Spss/README.md) reads and writes survey files, which bring their own
types. The [Arrow package](../numerics/src/Axiotypic.DataFrames.Arrow/README.md) exchanges record batches, files and
streams. The [MachineLearning adapter](../learning/src/Axiotypic.MachineLearning.Modeling/README.md) supports feature
preparation, ridge regression and prediction from a saved fit.

A researcher receives attendance records from two sites and wants to summarize hours by site, then predict a test
score. The examples use the same five observations from a database and a [CSV file](data-frames-plan.md#stage-2-import-without-losing-information).
A blank fee means that nobody recorded it. A zero fee means the participant paid nothing. The distinction must survive
import, grouping and export.

| Case | Site as received | Hours | Fee | Score |
| --- | --- | ---: | ---: | ---: |
| 001 | `" A "` | 0 | 0.00 | 5 |
| 002 | `" B "` | 2 | 12.50 | 8 |
| 003 | `"B"` | 0 | missing | 6 |
| 004 | `"A"` | 2 | 7.50 | 7 |
| 005 | `"A"` | missing | 0.00 | 6 |

After trimming the names, site A has three participants and two recorded durations. Site B has two participants and
two durations. Both means are 1 hour. The mean of the four recorded fees is 5.00. Filling the gap with zero would
give 4.00 and understate the mean of the known fees.

## Use the current libraries

Use [DataFrames](../numerics/src/Axiotypic.DataFrames/README.md#bind-columns-by-name-and-type) to find one named
series of an exact type or to bind several columns in one pass.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

ReadOnlyDataFrame frame =
[
    ReadOnlySeries.Create(["001", "002"], name: "case"),
    ReadOnlySeries.Create([0d, 2d], name: "hours")
];
var hours = Col.Named<double>("hours");
var fields = FrameSchema.Create(hours, Col.Named<string>("case"));
var times = frame.Bind(fields).Column(hours);
double mean = times.Mean(); // 1
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics

let frame =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "001"; "002" |], name = "case"),
        ReadOnlySeries.Create([| 0.; 2. |], name = "hours")
    )

let hours = Col.Named<float>("hours")
let fields = FrameSchema.Create(hours, Col.Named<string>("case"))
let times = frame.Bind(fields).Column(hours)
let mean = times.Mean<float>() // 1
```

[Modeling](../numerics/src/Axiotypic.Statistics.Modeling/FrameExtensions.cs) forwards `RequireUniqueSeries` to `Column`.
[Plot](../plot/src/Axiotypic.Plot/Source.cs) uses the same name index as `Bind` and still copies each column
when first asked for its values. A binding itself shares the series. Bind again to see a replacement.

## Name the data once

Use `frame.Column<double>("hours")` for one calculation. For repeated work, name each requirement once. A column
reference says what to look for. It holds no data, so another frame can supply the same column in another position.
The next examples start afresh and share these declarations. For `NullAs` and the import methods, reference
the [Import package](../numerics/src/Axiotypic.DataFrames.Import/README.md) and open `Axiotypic.DataFrames.Import`.

```csharp
var caseId = Col.Named<string>("case");
var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var score = Col.Named<double>("score");

var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score);
```

```fsharp
let caseId = Col.Named<string>("case")
let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let fee = Col.Named<NaValue<decimal>>("fee")
let score = Col.Named<float>("score")

let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan), fee, score)
```

Here `NaValue` comes from `Axiotypic`. In F#, `float` is the same type as C# `double`. A case number is text so that
`"001"` stays distinct from `"1"`. Neither a case number nor a fee becomes a predictor merely because the frame has it.

| Type or call | Contract |
| --- | --- |
| `ColumnRef<T>` from `Col.Named<T>` | An immutable name and supported series type. Reject a blank name or an unsupported type at construction. |
| `frame.Column(reference)` | Return an `IReadOnlySeries<T>`. Check the name with ordinal, case-sensitive equality, then check the type. Never convert. |
| `frame.Column<T>(index)` | Use a zero-based position for unnamed or repeated columns. Give the result a unique name before saving a recipe. |
| `FrameSchema.Create(params IFrameField[] fields)` | Copy the unique field names and element types in declaration order. The importer also uses the source bindings, conversions and missing rules on its fields. |
| `frame.Bind(schema)` | Resolve the fields once. `binding.Column(hours)` returns the original typed series. |
| `frame.DescribeColumns()` | Report names, positions, types, categories and ordering without scanning values. `frame.Profile()` scans each column for missing, present and distinct present counts. |
| `frame.Check(schema)` | Check the destination names and element types, without parsing or reading cells. Report all absent, ambiguous and mistyped fields. An explicit exact match also rejects extras. |

`Bind` checks all required names in one pass. It reports both positions for a duplicate, even if only one column
has the requested type. A type error names the actual and expected types. The name indexer selects the first match.
A binding keeps the original series, so bind again if you replace a column.

## Read from .NET sources

The application owns the connection, query, parameters and transaction. Push projections, joins and filters into the
query when the store can perform them economically. The [ADO.NET reader][reader] already handles the provider.
Start with its current result set, before the first row. A successful read leaves the reader open after the last row.
Import never calls `NextResult`. After a failure the reader stays open, but its position is unspecified.
The caller also owns a supplied stream. Here `ct` is a cancellation token.

```csharp
await using var reader = await command.ExecuteReaderAsync(ct);
var train = await reader.ReadFrameAsync(schema, ct);
```

```fsharp
let readVisits (command: System.Data.Common.DbCommand) (ct: System.Threading.CancellationToken) =
    task {
        use! reader = command.ExecuteReaderAsync(ct)
        return! reader.ReadFrameAsync(schema, ct)
    }
```

### Read and write CSV

Reference the [CSV package](../numerics/src/Axiotypic.DataFrames.Csv/README.md) and import
`Axiotypic.DataFrames.Csv`. The same schema describes the input and output files.
Here `stream` and `output` are separate streams owned by the caller.

```csharp
var csv = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA");
var import = await CsvFrames.ReadWithReportAsync(stream, schema, csv, ct);
var accepted = import.Frame;
var rejected = import.RejectedCount;
await CsvFrames.WriteAsync(output, accepted, schema, csv, ct);
```

```fsharp
let copyCsv (stream: System.IO.Stream) (output: System.IO.Stream) (ct: System.Threading.CancellationToken) =
    task {
        let csv = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA")
        let! result = CsvFrames.ReadWithReportAsync(stream, schema, csv, ct)
        do! CsvFrames.WriteAsync(output, result.Frame, schema, csv, ct)
        return result.Frame, result.RejectedCount
    }
```

Use either result as `train` in the examples below. Appending the two frames would count everyone twice.
An adapter resolves column positions and types before reading. It may have to read fields in source order, even
when the output columns follow a different order. Read the source once. Validate a record before adding its values
to the column buffers. A zero-row result still has typed columns.

### Read a file with fixed positions

Give the reader a [layout](../numerics/src/Axiotypic.DataFrames.Import/README.md#read-a-file-with-fixed-positions) in place
of a schema. It holds the start and width of each field, from the document that comes with the file. The
[example](../numerics/samples/BirthRecords/README.md) reads five birth records in batches.

### Read an SPSS survey

Reference the [SPSS package](../numerics/src/Axiotypic.DataFrames.Spss/README.md) and import `Axiotypic.DataFrames.Spss`.
A `.sav` file gives the name and type of each column, so the reader needs no schema. Bind the columns that the analysis
needs, so that a file without them fails at once. The examples use the
[survey of the sample](../numerics/samples/SpssSurvey/README.md).

```csharp
var clinic = Col.Named<string>("clinic");
var satisfaction = Col.Named<double>("satisfaction");

var survey = await SpssFrames.ReadAsync(stream, ct);
var columns = survey.Frame.Bind(FrameSchema.Create(clinic, satisfaction));
var question = survey.Variable(satisfaction).Label; // How satisfied were you with your visit?
var answered = columns.Column(satisfaction).Count(value => !double.IsNaN(value)); // 4 of 7
var means = survey.Frame.GroupByColumns(clinic).Summarize(satisfaction.Mean(Missing.Omit).As("mean")); // 3 and 3.5
```

```fsharp
let clinic = Col.Named<string>("clinic")
let satisfaction = Col.Named<float>("satisfaction")

let readSurvey (stream: System.IO.Stream) (ct: System.Threading.CancellationToken) =
    task {
        let! survey = SpssFrames.ReadAsync(stream, ct)
        let columns = survey.Frame.Bind(FrameSchema.Create(clinic, satisfaction))
        let question = survey.Variable(satisfaction).Label // How satisfied were you with your visit?
        let answered = columns.Column(satisfaction) |> Seq.filter (System.Double.IsNaN >> not) |> Seq.length // 4 of 7
        let means = survey.Frame.GroupByColumns(clinic).Summarize(satisfaction.Mean(Missing.Omit).As("mean")) // 3 and 3.5
        return question, answered, means
    }
```

A survey can declare that some codes are not answers, such as 98 for "Don't know". The reader makes these missing, so
they do not change the mean. It puts the reason in a second column, `satisfaction_reason`. The package guide shows how to
[leave out the reasons or keep the codes](../numerics/src/Axiotypic.DataFrames.Spss/README.md#codes-and-labels).

The questions, codes and measurement levels are in `survey.Variables` and not in the frame. Keep the survey as well as
the frame if a later step needs them.

To write a `.sav` file, pass an `SpssDataset` to `SpssFrames.WriteAsync`. After a change to the rows or columns,
`survey.WithFrame(frame)` keeps the descriptions. The writer stops before the first byte if the file cannot hold a column.
The [example](../numerics/samples/SpssExport/README.md) writes a frame and reads it again.

### Records and column buffers

For records from an application or a query, specify selectors. Each selector identifies a source property and
the target column without reflection. Here the C# source is a record with a string case identifier and nullable hours.

```csharp
var mapping = FrameRows.For<Attendance>()
    .Column(caseId, row => row.CaseId)
    .Column(hours, row => row.Hours ?? double.NaN);

ReadOnlyDataFrame visits = mapping.Read(records);
var later = await mapping.ReadAsync(asyncRecords, ct);
```

```fsharp
type Attendance = { CaseId: string; Hours: float option }

let mapping =
    FrameRows.For<Attendance>()
        .Column(caseId, fun row -> row.CaseId)
        .Column(hours, fun row -> defaultArg row.Hours nan)

let visits = mapping.Read(records)
let later = mapping.ReadAsync(asyncRecords, ct)
```

In C#, `Attendance.Hours` is a `double?`. The two sources implement `IEnumerable<Attendance>` and
`IAsyncEnumerable<Attendance>`. Let the application decide when to leave a database query and begin enumeration.

For arrays already held by the caller, use `ReadOnlySeries.Create` and `ReadOnlyDataFrame.Create`. The array overload
shares storage. The span overload copies values. A columnar adapter should fill whole buffers directly. Never force
a columnar source through one object per cell.

### Read and score one batch at a time

For a large result, choose a positive batch size and use `ReadBatchesAsync` on a record mapping, a database
reader or `CsvFrames`. Each call returns an `IAsyncEnumerable<ReadOnlyDataFrame>`. The importer checks the schema
once per enumeration. The last frame may have fewer rows. Empty input with a valid schema yields no frames.
Each frame owns its columns, so keeping one while reading the next is safe.

The [C# and F# programs](../learning/samples/ScoreBatches/README.md) fit one predictor on the five training
visits and score three new visits from CSV. With two rows per batch, the last batch has no observed hours.
The fitted predictor still uses the training mean of one hour. Fitting a fresh model or computing a mean
on each batch would change the analysis.

Process and release each batch to bound the memory used by the importer. Collecting every frame keeps all
its values in memory. Sorting or grouping a batch only considers its rows. A group may span several batches.

See the [record and query examples](../numerics/src/Axiotypic.DataFrames.Import/README.md#read-in-batches)
and the [CSV rules](../numerics/src/Axiotypic.DataFrames.Csv/README.md#read-in-batches) for cancellation,
error positions and ownership.

### Missing fields, bad fields and failed reads

| Input | Rule |
| --- | --- |
| Database null or a declared missing token | Use the requested NA type. For a plain type require an explicit rule such as `hours.NullAs(double.NaN)`. Reject a missing required field. |
| Empty text or `"NA"` in a string column | Preserve the text unless the caller declared it missing for this column. An empty field is present in the record. A short record has too few fields and fails the width check. |
| A valid decimal outside the exact range or precision | Report the loss. Never convert through `double`. See [decimal input](data-frames-decimal.md#read-exact-values). |
| A value outside a declared category set | Report the key as invalid. Keep a declared but unused category. Do not change the set. |
| Missing header, repeated requested header, unsupported source type | Fail before returning rows. Require an alias or explicit conversion. |
| Broken quoting with no reliable next record, I/O error, cancellation or a throwing selector | Stop the read. Propagate the cause. Never report the prefix as a complete import. |

`ReadFrameAsync` stops on the first bad record. `ReadWithReportAsync` can skip a whole recoverable record. Its result
carries the accepted frame, source indices, total counts by reason, a bounded sample of issues and a flag for omitted
examples. Count a rejected record once even if two fields failed. Each issue gives the source, zero-based record
index, input column when known, expected type and reason. In CSV, index the first data record as zero, excluding
the header. Also report the starting line, counted from one including the header. A quoted newline does not start
another record. Do not include raw values or connection strings by default.

CSV uses UTF-8, double quotes and ISO dates. Set the delimiter, numeric culture and limits in `CsvOptions`.
`CsvFrames.Preview(stream, 100, csv)` samples up to 100 records and reports conflicting types. It consumes the stream
and can read ahead. Rewind or reopen the input before importing. Skip this step for a one-use stream.
Only the supplied schema determines the types in the frame.

For a visit date, declare [`DateOnly` or `NaValue<DateOnly>`](../numerics/src/Axiotypic.DataFrames/README.md#plain-dates).
Import reads a `DateOnly` directly. To use a `DateTime`, choose how to discard the time. Write dates as
`yyyy-MM-dd` in CSV and JSON. Declare a missing token for CSV. JSON uses `null` for a missing date.

Use [tagged frame JSON](data-frame-json.md) for supported types, categories and value labels. It omits custom comparers
and the order flag on an empty category set. It excludes 128-bit integers. Reject a request for an exact round trip if
the format cannot preserve the input. A JSON array of row objects needs its own adapter. CSV output needs explicit
missing tokens, escaping and collision checks. Keep types, labels and category definitions in a companion schema.

## Work on the frame

`DataFrame` and `ReadOnlyDataFrame` enumerate columns. LINQ's `Select` and `Where` already operate on those columns.
Use `SelectColumns` for columns and `FilterRows` for rows. The [DataFrames examples](../numerics/src/Axiotypic.DataFrames/README.md#select-rows-and-columns)
show how to select, drop, rename and compute columns, and how to select, copy or slice rows in the current source.
Calls that produce a frame run immediately and return a `ReadOnlyDataFrame`.

Trim the site names before grouping. The [C#](../numerics/src/Axiotypic.DataFrames/README.md#clean-and-group-rows)
and [F#](../numerics/src/Axiotypic.DataFrames.FSharp/README.md#clean-and-group-rows) examples build the input in memory.

```csharp
var bySite = train
    .SelectColumns(site, hours)
    .WithColumn(site.Trim())
    .GroupByColumns(site)
    .Summarize(
        Rows.Count().As("participants"),
        hours.CountPresent().As("recorded"),
        hours.Mean(Missing.Omit).As("mean_hours"));
```

```fsharp
let bySite =
    train
    |> Frame.selectColumns [ site; hours ]
    |> Frame.withColumn (site.Trim())
    |> Frame.groupByColumns [ site ]
    |> Frame.summarize [
        Rows.Count().As("participants")
        hours.CountPresent().As("recorded")
        hours.Mean(Missing.Omit).As("mean_hours")
    ]
```

| `site` | `participants` | `recorded` | `mean_hours` |
| --- | ---: | ---: | ---: |
| A | 3 | 2 | 1 |
| B | 2 | 2 | 1 |

Each participant has one row in this example. For repeated visits, count distinct participant identifiers instead.
`CountPresent` and the mean use only recorded durations. Filtering first would remove case 005 from the participant
count and lose any site with no recorded hours. Grouping first keeps that site with a positive participant count,
zero recorded durations and a missing mean.

To group by a number, first [put it in bins](../numerics/src/Axiotypic.DataFrames/README.md#put-numbers-in-bins), such as
ages in age bands. The [example](../numerics/samples/AgeBands/README.md) uses the bands of one survey on the next.

`GroupByColumns` computes group membership once. Keep the input stable until the last summary, or group a
snapshot. `groups.Members(0)` returns a `RowSelection` for A. Apply it to the source indices to find the
original observations. `groups.DuplicateRows()` returns all occurrences of repeated keys, in input order.

The F# functions take the frame or groups last. `Frame.selectColumns` expects a list of the common, non-generic
reference type. Keep the typed references for calculations. Use `Frame.members 0` and `Frame.duplicateRows`
to get the same selections in an F# pipeline.

### How operations change rows and columns

| Operation | Observable behavior |
| --- | --- |
| `SelectColumns`, `DropColumns`, `RenameColumn` | Respect the requested order. Reject output name collisions. Rename locally, without changing a shared series. Reject dropping the last column of a nonempty frame because it would lose the row count. |
| `WithColumn` | Replace a unique column in place in the output order, or append a new name. Accept a named expression or a typed series of matching length. Evaluate against the input. Chain calls to refer to earlier results. |
| `TakeRows`, `FilterRows` | Apply one index array to every column. Taking rows permits repeats. Filtering keeps input order. |
| `SliceRows`, `Snapshot` | Borrow a contiguous range of built-in columns or copy the entire frame. |
| `SortRows` | Specify a direction and missing placement per key. Respect declared category order and keep tied rows in input order. |
| `Trim`, `Recode` | Translate present keys, unused levels and value labels. Reject a merge of two labeled keys. |
| `ConvertChecked` | Use the destination type and name. Conversion may round or truncate. Reject overflow and missing values the destination cannot store. |
| `DropMissing`, `FillMissing` | Drop rows missing any named value, or supply a present constant for one column. A mean learned for prediction belongs in a fitted recipe. |
| `DistinctRows`, `GroupByColumns` | Use the specified keys and their equality rules. Keep the first occurrence order. Put missing keys together by default. Make the choice of retained row explicit for duplicate keys with conflicting data. |
| `Summarize` | Distinguish row count from present count. Propagate missing inputs unless the user filters or requests omission. A mean with no observed values is missing. Require a result type that can store it. |
| `RollingCountPresent` | Count the present values in each row and a number of rows before it in the group, in input order. A gap takes up a row. At the start of a group, count the rows available. Accept any column type. |
| `RollingSum`, `RollingMean` | Sum or average the present values in the same windows. Below a minimum number of present values, give a missing result. Use the result types and checks of the grouped sum and mean. Calculate each window afresh. |
| `RunningTotal` | Total each group up to and including each row, in input order. Use the result types and checks of the grouped sum. After a gap, stay missing or resume at the next present value, as the caller chooses. |
| `FillForward`, `FillBackward` | Copy the nearest earlier or later present value of the group into at most the given number of gaps. Return a new column with the source type, categories and labels. Filling backward uses later observations. |
| `ReconcileKeys` | Select rows with and without matches on both sides. Count all matching pairs without constructing them. Read only key values. |
| `Join`, `JoinWithPositions` | Choose an inner, left, full or right join, typed key pairs, the relationship and a row limit. Missing keys never match. Right joins follow right order, then left order within a match. Other joins follow left order, then right order. Full joins add unmatched right rows last. |
| `JoinAsOf` | Match each left row to the latest right row at or before its time, within the same group and an age limit. Keep every left row once. The last right row in input order wins a tie. Reject times that go back within a group. |
| `AppendRows` | Match columns by name, type, labels and category rules. Copy the first frame's rows followed by the second frame's rows. |
| `PivotLonger`, `PivotWider` | Stack like columns or spread a text column into headings. Specify a width limit when widening. Repeated cells require a combining function. |

For example, a left join of visits to a site table should require at most one site row per key. Two entries for A
would otherwise turn three visits into six. Report the duplicate before calculating a mean. An intentional
many-to-many join needs explicit permission to multiply rows and a bound on the output size.
The [C# and F# examples](../numerics/samples/CombineVisits/README.md) combine two batches of scores, match
visits to a site fee and recover the observations in visit order. See the
[join and pivot rules](../numerics/src/Axiotypic.DataFrames/README.md#combine-and-reshape-frames) for how to
resolve name collisions, handle gaps and interpret the source positions.

To check coverage first, call `ReconcileKeys` with the same key pairs and relationship. Use
[`Frame.reconcileKeys` or `Frame.reconcileKeysOn`](../numerics/src/Axiotypic.DataFrames.FSharp/README.md#check-coverage-before-joining)
in an F# pipeline. A blank fee and an absent fee record differ. The first matches on site. The second leaves
the visit in `LeftOnly`. Unused fee records appear in `RightOnly`. For exact coverage, require `OneToOne`
and check that both selections are empty. `PairCount` counts all pairs, but `MatchedLeft` and `MatchedRight`
each list rows once in their own source order. Use `JoinWithPositions` to identify the pairs.

To keep all visits and fees together, pass `JoinKind.Full` directly to the join. A fee without a visit
supplies its site for the left key column. Its left position is -1. A visit without a fee record has a
right position of -1. Only an absent record gives a negative position.

Use `JoinKind.Right` to keep every fee record in fee file order. Each fee appears once per matching visit,
in visit order, or once with a left position of -1 if no visit matches. The relationship still refers to the
original inputs. For example, `ManyToOne` requires the fee file to have unique present keys.

To match each visit to the latest reading at or before it, use `JoinAsOf` or
[`Frame.joinAsOf`](../numerics/src/Axiotypic.DataFrames.FSharp/README.md#join-each-visit-to-the-latest-earlier-reading).
A reading from after the visit never matches. Set `maxAge` to ignore old readings. A right position of -1 means that no
reading matched. If the position is 0 or more but the measurement is missing, the latest reading has no measurement.

`FilterRows` accepts a Boolean mask or a predicate. Reject a mask of the wrong length. For a three-valued predicate,
reject an unknown result unless the caller chooses to keep or discard it. `IsPresent` always yields true or false.
Use the [existing missing test](../numerics/src/Axiotypic.DataFrames/CategorySet.cs) for NA and floating NaN.
Infinity counts as present. Check finiteness when an estimator requires it.

### Keep rows aligned

A user may keep weights, identifiers or observation contexts outside the frame. Expose the positions as an alternative
to filtering immediately.

```csharp
var kept = train.SelectRows(hours.IsPresent());
var known = train.TakeRows(kept);
var knownWeights = kept.Apply(weights);
var sourceRows = kept.Apply(sourceIndices);
```

```fsharp
let kept = train.SelectRows(hours.IsPresent())
let known = train.TakeRows(kept)
let knownWeights = kept.Apply(weights)
let sourceRows = kept.Apply(sourceIndices)
```

Here `weights` and `sourceIndices` are arrays aligned to `train`. The selection contains `[0, 1, 2, 3]` and expects
five inputs. A second selection indexes the result of the first. Use `kept.Then(next)` to recover original positions.
A selection checks length. It cannot detect two unrelated frames of equal length. Match by a stable key across
sources. A join needs two positions per output row, including an absent side. A group needs its member positions.

[Measured columns](../site/guides/measurements/select-observations.qmd) already retain
source indices, presence and exclusions. Preserve that information with the same selection. A frame's NA alone
cannot distinguish "declined" from "not recorded". Keep the observation batch when that distinction matters.

### Ownership and metadata

A read-only series can still share writable storage. Reuse unchanged columns on projection. A rename shares values
but owns its name. `SliceRows` shares a range of built-in series. A custom series can expose just a span, so
the frame copies its values. A general row selection copies into typed arrays.
`Snapshot()` copies values, category membership and labels. Follow the [series rules][storage] for comparers.
The caller must keep borrowed data stable during a call. A fitted transform owns its state after the call.

Selection preserves category keys, declared order, unused levels, equality and value labels. A computed column
gets a new type and no inherited labels unless the operation defines how to translate them. Reject a recode that
merges incompatible labeled keys without a new definition. Numeric storage alone does not make a category continuous.

## Fit a recipe on training rows

The [MachineLearning.Modeling package](../learning/src/Axiotypic.MachineLearning.Modeling/README.md#fit-a-feature-plan)
supports [separate transformations for different columns][compose]. It uses [MachineLearning's fitted transforms][learn]
and [Modeling's design schema][model]. Open `Axiotypic.MachineLearning.Modeling` and use the column references above.
Only `Fit` reads training values. The resulting encoder can transform other rows without changing what it learned.

```csharp
ReadOnlyDataFrame newVisits =
[
    ReadOnlySeries.Create([" A ", "B"], name: "site"),
    ReadOnlySeries.Create([double.NaN, 2d], name: "hours")
];
var features = Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment(reference: "A", levels: ["A", "B"]));

var encoder = features.Fit(train);
var matrix = encoder.Transform(newVisits);
```

```fsharp
let newVisits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; "B" |], name = "site"),
        ReadOnlySeries.Create([| nan; 2. |], name = "hours")
    )

let features =
    Features.Combine(
        hours.ImputeMean().Standardize(),
        site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |])
    )

let encoder = features.Fit(train)
let matrix = encoder.Transform(newVisits)
```

`newVisits` needs just `site` and `hours`, in either order. The fitted encoder repeats the trim. It fills missing
hours with the training mean and applies the training scale. Site A has indicator 0 and site B has 1. Ridge supplies
the intercept. Selecting B as a reference instead would change the interpretation of the coefficient.

For the fit on all five rows, the observed hours are 0, 2, 0, 2. Their mean is 1. After filling, the sum of squared
distances from 1 is 4. The population variance is 4/5 because five values reach the scaler. The rows
`(" A ", missing)` and `("B", 2)` must therefore yield `[0, 0]` and `[1 / sqrt(0.8), 1]`. These are checks of the
feature matrix. They say nothing about predictive accuracy on five observations.

### What a recipe promises

1. **Bind roles.** Name predictors explicitly. The encoder rejects a target or split key reused as
   a predictor. It does not accept weights. Reject missing or nonfinite targets before splitting. To omit these rows,
   first [select them out](#keep-rows-aligned) and keep the source positions. Never fill a target.
2. **Fit independently.** Split rows before fitting anything, including learning category levels or registering a
   `DesignMatrixBuilder`. For each fold, fit a fresh recipe and estimator on training rows. Apply both to held-out
   rows and restore predictions to source order. This prevents [information from the test set affecting training][leak].
3. **Apply in order.** Steps in one branch run in declaration order. Branches read the same input rows. Combine
   their outputs in branch order. Keep a source name, step and category key for each output. Preserve one output
   row per input row. Reject a learned transformation that tries to sort, filter or duplicate rows.
4. **Keep the fitted rules.** Freeze the means, scales, category order, reference keys and comparison rules.
   Use user-declared levels even if a fold lacks one. Infer undeclared levels from training rows only. Reject unseen
   keys by default. If the user requests a separate indicator for unknown keys, allocate it at fit time. Never
   encode an unseen or missing key as the reference. Reject a changed comparer or input type.
5. **Expose the result.** `features.Fit(train).Transform(newVisits)` works without an estimator. Return the encoded
   matrix with ordered feature descriptions. Provide `TransformInto` for a caller's buffer. Check the shape first.
   Use dense doubles for the first implementation. A sparse branch must never silently allocate a dense matrix.

The summary omits missing hours from its mean. The model fills them with the training mean. This reduces the
population variance here from 1 to 0.8. It cannot tell us why an observation is missing.

### Inspect a transformation without a model

Use the same recipe to create a [design matrix](../numerics/src/Axiotypic.Statistics.Modeling/DesignMatrix.cs) for another
consumer. For this example, `newVisits` contains the two rows above. Use the fitted recipe on both frames. Pass
the original plan to cross-validation so each split still fits its own recipe.

```csharp
var name = encoder.Columns[1].DisplayName; // site[B]
var reference = ((FittedTreatmentFeature)encoder.Features[1]).ReferenceLevel; // A
var indicator = matrix[1, 1]; // 1
```

```fsharp
let name = encoder.Columns[1].DisplayName // site[B]
let reference = (encoder.Features[1] :?> FittedTreatmentFeature).ReferenceLevel // A
let indicator = matrix[1, 1] // 1.
```

The matrix schema sees prepared inputs. Calling `matrix.Schema.Transform` directly on raw observations would skip
trimming, filling and scaling. Keep the complete encoder with the predictor. Use the column's components and
position to identify it. A display name can coincide with a literal name in the source.

### Add a step

Use a typed series operation for a fixed rule, such as converting minutes to hours. It can be called immediately
or stored in a recipe. The rule declares its input and output types and how it treats missing values and metadata.
Users can supply the result of their own series calculation to `WithColumn` without implementing a transformer.

A learned step has two objects. A reusable plan describes its inputs and options. Its `Fit` method returns an
immutable object with the learned values and output fields. That object exposes `Transform` and may offer
`TransformInto`. When fitting a chain, apply each fitted step to the training rows before fitting the next step.
Expose a user-defined fitted step first through a typed adapter once two built-in steps share this contract.
Keep the initial interface independent of estimators, file formats and data providers.

### Fit and validate ridge regression

Open `Axiotypic.MachineLearning` as well as the adapter. Use the five visits in `train` and the feature plan above.
Each of the five folds tests one visit. The encoder and ridge coefficients use the four other visits.
Then fit the plan on all five rows for future predictions.

```csharp
var plan = features.Then(Regressors.Ridge(penalty: 1));
var report = FrameValidation.CrossValidate(plan, train, score, Splits.KFold(5),
    Metrics.RootMeanSquaredError, splitKey: caseId);
var fitted = plan.Fit(train, target: score);
var predictions = fitted.Predict(newVisits);
```

```fsharp
let plan = features.Then(Regressors.Ridge(penalty = 1.))
let rmse = RegressionMetric(fun y p -> Metrics.RootMeanSquaredError(y, p))
let report = FrameValidation.CrossValidate(plan, train, score, Splits.KFold(5), rmse, splitKey = caseId)
let fitted = plan.Fit(train, target = score)
let predictions = fitted.Predict(newVisits)
```

Read `report.Predictions[4]` for the held-out prediction for case 005. It is 6.25. The
[runnable example](../learning/samples/Attendance/README.md) shows how to check that value in isolation.
The adapter uses MachineLearning's [population scale](machine-learning-api.md#named-data) once and leaves the site
indicator unscaled. Ridge supplies the intercept. A failure in any fold stops the run.

`splitKey` checks that the identifier exists and has no other role. It does not choose a split. For repeated
visits per participant, pass the participant labels to `Splits.GroupKFold`. To replay a fixed split after
sorting, look up the fold number by identifier for each row in the new order and pass those numbers to
`Splits.FromAssignments`. Match each prediction to the identifier at its source position.

### Save and reuse a fitted rule

The package can save the fit on all five visits. The program that makes predictions needs just the
[prediction file](saved-files.md#the-fields-of-a-frame-predictor) and the new `hours` and `site` columns.
It can read them in either order. The saved encoder trims site names and uses the original training mean,
population scale and category keys.

```csharp
using var stream = new System.IO.MemoryStream();
fitted.Save(stream);
stream.Position = 0;
var loaded = FittedFrameRidge.Load(stream);
var scores = loaded.Predict(newVisits);
```

```fsharp
let predictAgain (model: FittedFrameRidge) =
    use stream = new System.IO.MemoryStream()
    model.Save(stream)
    stream.Position <- 0L
    let loaded = FittedFrameRidge.Load(stream)
    loaded.Predict(newVisits)

let scores = predictAgain fitted
```

The scores are about 6.18 for missing hours at A and 7.56 for two hours at B. The
[file-based examples](../learning/samples/SavedAttendance/README.md) show how to fit in one language
and load in the other. A reader can make predictions without opening the original database or CSV file.

[reader]: https://learn.microsoft.com/en-us/dotnet/api/system.data.common.dbdatareader
[storage]: ../numerics/src/Axiotypic.DataFrames/README.md#series-storage
[compose]: https://scikit-learn.org/stable/modules/generated/sklearn.compose.ColumnTransformer.html
[leak]: https://scikit-learn.org/stable/common_pitfalls.html#data-leakage
[learn]: ../learning/src/Axiotypic.MachineLearning/README.md
[model]: ../site/guides/modeling/build-a-design.qmd#predict-on-new-rows
