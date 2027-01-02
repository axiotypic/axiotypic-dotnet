# Building data preparation for DataFrames and MachineLearning

[Design and examples](data-frames.md) · [Decimal investigation](data-frames-decimal.md) ·
[Machine learning plan](machine-learning-plan.md)

The first useful release should let someone read the same observations from .NET records, a database reader and CSV,
explain every omitted row, and get the same grouped means in C# and F#. A second release should let that person fit
and save a prediction rule without preparing a matrix by hand. The [workplan](workplan.md) explains how to track
tasks and their status. The numbers here describe dependencies between changes.

## Where the code belongs

| Project | Responsibility | Dependencies |
| --- | --- | --- |
| `Axiotypic.DataFrames` | Column references, lookup, row selections, typed expressions, frame operations, decimals and calendar dates | Existing dependencies. Keep provider and MachineLearning references out. |
| `Axiotypic.DataFrames.FSharp` | Functions that take the frame last and call the C# methods | DataFrames. Put signatures and ownership rules in the `.fsi` file. |
| [`Axiotypic.DataFrames.Import`](../numerics/src/Axiotypic.DataFrames.Import/README.md) | Import schema, typed column builders, record selectors, `DbDataReader` in both directions, files with fixed positions, the text parsers that CSV shares, and diagnostics | DataFrames, Numerics and the .NET libraries. No database driver. |
| [`Axiotypic.DataFrames.Csv`](../numerics/src/Axiotypic.DataFrames.Csv/README.md) | CSV reader, writer and schema preview | Import and the .NET libraries. See the [parser comparison](#stage-2-import-without-losing-information). |
| [`Axiotypic.DataFrames.Arrow`](../numerics/src/Axiotypic.DataFrames.Arrow/README.md) | Exchange typed columns with Arrow record batches, files and streams | DataFrames and Apache.Arrow. |
| [`Axiotypic.DataFrames.Spss`](../numerics/src/Axiotypic.DataFrames.Spss/README.md) | Reader and writer for SPSS data files, with the description of each column | Import and the .NET libraries. The [trial](../numerics/samples/SpssSurvey/README.md#why-we-wrote-our-own-reader) says why we wrote our own reader. |
| `Axiotypic.MachineLearning` | Fitted numeric operations independent of frame names, validation and metrics | Numerics. Keep existing tensor, sparse and text entry points. |
| `Axiotypic.MachineLearning.Modeling` | Named recipes, encoding, validation of a frame, prediction and saved models | MachineLearning and Modeling, as in the [dependency plan](machine-learning-execution.md#dependency-direction). |

Create another project only when its first consumer or an optional dependency requires it. DataFrames defines
`IFrameField` with a name and element type. The non-generic `ColumnRef` implements it and `ColumnRef<T>` derives from
that class. Import accepts a reference as a field or supplies its own implementation with a source binding and
conversion rule. Put `NullAs` in Import and `ImputeMean` in MachineLearning.Modeling as extension methods. This keeps
DataFrames independent of both consumers and avoids implicit conversions in F#.

## Changes in order

| Change | Needs | Deliverable | Decisive check |
| --- | --- | --- | --- |
| 1. Column binding | Existing frames | Typed lookup, names and positions, schema inspection | Reordered columns work. Two columns called `hours` fail even if their types differ. |
| 2. Decimal storage | Existing Core and DataFrames | `NaValue<decimal>` series, rows and JSON | Distinguish missing from zero. Preserve 12.50 and both limits. Reject inexact numbers. |
| 3. Row and column operations | 1 | Projection, rename, replacement, selection and snapshots | One selection aligns values, weights and source indices. A rename leaves the original name alone. |
| 4. Read records and result sets | 1, 2 for fees | Schema, builder, import result, synchronous and asynchronous reads | A one-pass sequence and a `DataTableReader` produce identical columns. |
| 5. Read and write CSV | 4 | Optional adapter, explicit missing tokens and parse errors | The same records give the same frame. A rejected row never shifts one column. |
| 6. Clean and summarize | 3, 4 for import reports | Fixed rules, profiles, grouping, summaries and F# helpers | Reproduce the attendance summary and identify the observation missing its fee. |
| 7. Fit numeric and categorical features | 1, 3, 6 for fixed rules | Fitted branches, feature names and a dense result | Recover the hand-calculated feature rows and reject an unknown site. |
| 8. Fit and validate a predictor | 7 | Ridge regression over frames and independent fits per split | A held-out extreme cannot change a training mean, scale or coefficient. |
| 9. Save the fitted predictor | 8 | Versioned prediction file and load method | Reload in another process and language with identical predictions. |
| 10. Combine and reshape frames | 3, 6 | Key reconciliation, checked joins, append, pivots and row mappings | Find unmatched rows on both sides. A repeated lookup key fails before multiplying visits. |
| 11. Stream batches | 4, 5, 8 for prediction | Owned frames from asynchronous records, a result set or CSV | A fitted predictor gives the same scores across batch sizes. |
| 12. Read SPSS surveys | 4 for limits and errors | Typed columns, questions, labels, and a reason for each missing answer | The values, labels and missing answers match those of pyreadstat. A shortened file never looks complete. |
| 13. Write to a database | 4 for the types and tests | A frame as a `DbDataReader` for a driver's own bulk loader | The five visits survive a round trip through SQLite, PostgreSQL and SQL Server. A missing value becomes null. |
| 14. Write SPSS files | 12 | Names, questions, labels, missing codes, dates and texts, with an error for what the format cannot hold | pyreadstat reads the same values and descriptions. A file read and written again keeps them. |

Changes 1 and 2 are independent. Build 3 and 4 against the same field definitions. Changes 1 to 6 cover the first
release and 7 to 9 cover the second. Schedule 10 and 11 according to demand from analyses. Split any row of this table
into smaller pull requests when its tests can stand alone.

## Stage 1. Bind and select data

**1. Bind typed references.** Start with [the shared frame interface][frames], [Modeling lookup][lookup] and
[Plot input][source]. Compile the proposed calls in both languages against a small set of signatures before publishing
them. Check `params` calls, mixed column types, F# lists, optional arguments and generic method inference. Exercise
mutable and read-only inputs and a custom implementation of `IReadOnlyDataFrame`. Share validation without changing
the time at which Plot copies a column.

Build a name index once per multi-column operation. Record the first two positions of a duplicate. Map required
columns to typed series before entering a row loop. Reject unknown types before allocating a destination. Test blank
names, unnamed columns, case differences, empty frames and a changed column between calls.

**2. Use decimal storage.** For a field that can be missing, use the [`NaValue<decimal>` series and JSON
format](data-frames-decimal.md#changes-in-dataframes) from [issue #742](https://github.com/axiotypic/axiotypic-dotnet/issues/742).
Keep ordinary decimal conversions and files unchanged. A generic mean over the wrapper and a mask for every
series are separate decisions.

**Store plain dates.** Use [`DateOnly` for calendar days](../numerics/src/Axiotypic.DataFrames/README.md#plain-dates)
and `NaValue<DateOnly>` for dates that can be missing. Append tags 40 (`date`) and 41 (`na_date`) after
`NaDecimal`. Keep day zero distinct from NA in cells, groups and joins. Resample by calendar day and return
`DateOnly` period starts. Check the periods against the same observations at midnight UTC.

Import accepts a driver's `DateOnly` directly. Dropping the time from a `DateTime` requires a converter. JSON and
CSV use only `yyyy-MM-dd`. JSON represents NA as `null` and CSV uses the column's declared token. Verify both
ends of the date range, leap day and NA in the same files from C# and F#. Check generated JSON under Native AOT
and in two local time zones.

**3. Select rows and columns.** Represent a selection by its input length and an owned array of source positions.
Validate the entire array before copying anything. For two selections `a` then `b`, compose with `a[b[i]]`. Verify
`[4, 0, 4]` followed by `[2, 1]` gives `[4, 0]`. Include the empty selection, a reversed selection and a mask of
the wrong length. Preserve metadata even when no rows survive.

Route each concrete element type to one typed copy loop. Keep the set of supported types independent of the JSON
codec list, which excludes 128-bit integers. Compare contiguous slices, general selections and snapshots after
mutating both source values and metadata. Reject an operation that would silently lose the row count. Verify that
the new frame still feeds Modeling and Plot without either library gaining a dependency on Data.

**Calculate and filter with several columns.** Bind the two or three inputs to `Col.Map`, `Col.Matches` or
`Col.MatchesNullable` before reading rows. Test both languages with scores that change from `[5, 6, 4]` to
`[6, 8, 7]`. Expect changes of `[1, 2, 3]`. With sites `[A, B, A]`, site A and a second score above 6 select
row 2. Using `Or` selects all rows. Negating the site test selects row 1.

Check both sides before the first callback. Evaluate each row from left to right. Skip the right test only
when the left decides the result. Combine true, false and unknown before applying one policy. Reject conflicting
policies when building a condition. For hours `[0, 2, 0, 2, missing]`, test for more than one hour and return
unknown for missing hours. With `Discard`, neither the condition nor its negation selects row 4.

**Put numbers in bins.** Turn a numeric column into ordered categories from edges that the caller gives. Test ages 14,
15, 24, 25 and missing with edges 15, 25 and 35, closed on the left. Expect an error for 14. With open ends, expect the
bands below 15, 15–24, 15–24 and 25–34, and a missing band. Keep the edges in an object of their own, so that new data
gets the categories of the training data. Take the edges of equal groups from the named quantile methods in Statistics.
Report repeated quantiles, because they leave fewer groups than the caller asked for. Compare the results with pandas.
Leave bins that depend on an outcome out of this change.

## Stage 2. Import without losing information

**4. Assemble a frame.** Define a field's logical name, source selector, destination type, missing policy and
optional conversion. Bind once. Read a record into typed temporary slots, check all fields, then append them
together. Grow buffers with checked arithmetic. Freeze them into owned columns before returning. A failure must
release rented buffers, dispose an enumerator and leave caller-owned readers and streams open.

Use the same import result for providers and files. Separate schema failures, record failures and interrupted reads.
Test cancellation before the first row and during a read. Use a fake reader with sequential access, two result sets
and an empty first result. Test a selector that throws and an enumerable that fails on a second pass.

Test real drivers too, because each one chooses its own .NET types. Only test projects reference a driver. Run SQLite in
every build, because it needs no server. Put drivers that need a server in
[a project of their own](../numerics/test/Axiotypic.DataFrames.Import.Providers.Tests/DatabaseTests.cs), and skip their
tests unless a variable [names the server](development.md#tests-that-need-a-database-server). Keep DuckDB out of the
solution because of its size. Check it with [a script](data-frames-sources.cs). Every source must give the five visits
and the grouped results of the worked example. The [guide to sources](data-frames-sources.md) has a recipe for each one.

**Write to a database.** Present the frame as a `DbDataReader`, because `SqlBulkCopy` and `DataTable.Load` read one and
the loops for other drivers can too. Do not copy the columns. Widen a type that one of the three databases lacks to one
that holds every value exactly, and reject a 128-bit integer, which has no such type. Turn a missing value into null.
Turn NaN into null too unless the caller asks to keep it, because SQL Server and SQLite cannot store it. Check the names
and types before the first row. Test every type of column through `ReadFrame`, with no gaps, some gaps, only gaps and no
rows. Leave the creation of tables, updates and SQL text to the caller, and add no package for a single database.

**5. Choose a CSV parser.** Compare existing .NET parsers on quoted newlines, doubled quotes, empty final fields,
UTF-8 split across buffers, duplicate headers, length limits, cancellation and a non-seekable stream. Check licensing,
dependency size, trimming and Native AOT. Reject a parser that silently converts records or cannot distinguish the
field states promised by the API. Record why the selected options meet the contract. Add a dependency only to
the adapter and put its version in [central packages](../Directory.Packages.props).

The adapter needs independent limits on decoded fields, columns and bytes. We tested two .NET parsers in Release on a
non-seekable stream with one-byte reads. We read the header as data and set the separator to comma. Both kept duplicate
names, split UTF-8 characters, quoted newlines, doubled quotes, blank records and empty final fields. Both rejected an
unclosed quote and a 9,001-field record with a small buffer limit. Both observed a pre-canceled read.

- [CsvHelper 34.1.0](https://www.nuget.org/packages/CsvHelper/34.1.0) (MS-PL or Apache-2.0, 296 KiB assembly) rejected a
  stray quote with `MalformedData` set to `Throw` and `SkipEmptyLines` disabled. It returned `12345` from `12345,6` with
  `MaxRecordSize` set to 4. We need a separate limit on the decoded field.
- [Sylvan.Data.Csv 1.4.4](https://www.nuget.org/packages/Sylvan.Data.Csv/1.4.4) (MIT, 97 KiB assembly) with `BufferSize`
  256 and `MaxBufferSize` 512 accepted a quote in unquoted text and skipped a literal `#comment` record. Publishing the
  probe with Native AOT reported trim warning `IL2104` for this assembly.

Both ran under Native AOT on Arm64 macOS without extra runtime packages on .NET 11. To enforce the limits before either
parser stored a whole record, the adapter would have to track delimiters, quotes and escapes itself.
[CsvRecords](../numerics/src/Axiotypic.DataFrames.Csv/CsvRecords.cs) does that once for both reads and previews.

**Read files with fixed positions.** Take the start and width of each field from the caller, because the file does not
have them. Count from 1, as the documents that describe such files do. Check the layout before reading: fields must fit
in the record and must not overlap by accident. Parse the text of a field as the CSV reader does. Report the record, the
field and the position of a bad value. Test a letter in a number, a shortened last record, and lines that are too long for
the buffer. Read one million records of 1,500 bytes with several batch sizes. Expect the same totals, and live memory that
follows the batch size.

**Share repeated text within one CSV column.** For `string` and `NaValue<string>`, look up the decoded characters before
creating a string. Use a seeded hash and compare the characters exactly. Preserve case, spaces and Unicode form.
Check missing tokens first. Leave conversions to the caller's function. A column can reuse strings across batches of
one read because strings cannot change. Each batch still owns its arrays.

Bound each lookup by both the number of names and their total length. Check how often the reader reuses a string in
each block of fields. Drop the lookup when most fields miss, even if the file began with repeated names. The
[Release comparison](../numerics/benchmarks/CsvText/README.md) covers repeated names, distinct identifiers and a
switch between the two.

Use this fixture for the [attendance example](data-frames.md). Quote the spaces deliberately.

```csv
case,site,hours,fee,score
001," A ",0,0.00,5
002," B ",2,12.50,8
003,B,0,,6
004,A,2,7.50,7
005,A,,0.00,6
```

Insert `006,A,oops,not-a-fee,9` between 002 and 003. The strict read fails at source index 2. The reporting read
returns five rows, one rejected record, two field errors and source indices `[0, 1, 3, 4, 5]`. A broken opening
quote with no next record instead fails the whole read. Check a final newline and no final newline. Round-trip the
accepted rows through CSV with an explicit schema and through tagged JSON with metadata.

**6. Clean and group.** Implement `Trim`, constant fill, checked conversion, recoding, stable sort and duplicate
detection over the typed loops. Build grouping once and reuse its membership for each summary. Test an empty
grouping, all-missing groups, unused categories, conflicting labels, case-insensitive categories and numeric codes
with a declared order. Compare a summary after sorting with the corresponding summary before sorting.

Keep sums, minima, maxima, distinct counts and [custom summaries](../numerics/src/Axiotypic.DataFrames/README.md#summarize-a-column-by-group)
in DataFrames. A custom function receives the group's present values in input order. Use checked
`NaInt<long>` for integer sums so that the result can represent NA and round-trip through JSON. Reject an
input or running total outside its range, including `long.MaxValue`, which represents NA. Preserve the column type
and metadata for minima and maxima. Require an order for categories. Match distinct keys as `Profile` does.

Put [sample variance, standard deviation, median and quantiles](../numerics/src/Axiotypic.Statistics/README.md#summaries-by-group)
in Statistics so that DataFrames stays independent of it. Call `Stats` on the original values. Reject category codes
in numeric summaries. Propagate missing values unless the caller asks to omit them. Keep groups with no present
values and report missing results. Sample variance and standard deviation also need at least two values.

For sites A and B, check score sums of 18 and 14, minima of 5 and 6, maxima of 7 and 8, medians of 6 and 7,
and sample standard deviations of 1 and √2. With `Missing.Omit`, fee totals are 7.50 and 12.50 and the counts of
distinct fees are 2 and 1. With the default rule, B has a missing fee total. Check that a custom sum matches the
built-in sum in C# and F#.

**First release check.** Run the [grouped summary](data-frames.md#work-on-the-frame) in C# and F# for each source.
Expect sites A and B in that order, participant counts 3 and 2, present duration counts 2 and 2, and means 1 and 1.
Repeat with both B durations missing. Keep B with two participants, zero recorded durations and a missing mean.
For the original fees, [select the present values](data-frames-decimal.md#what-works-today) and check that the
ordinary decimal mean is 5.00. With the inserted bad row, the missing fee belongs to source index 3, case 003.
Keep that row in the duration summary. Removing all incomplete rows fails this check.

**Keep one result per visit.** Reuse `GroupByColumns` for lags, differences, ranks and means in input row order.
Sort by date before grouping. With participants `[1, 2, 1, 2]` and scores `[10, 50, 11, 52]`, check that the previous
scores are `[NaN, NaN, 10, 50]`. Check that ties share the average rank, missing scores take no rank and missing
keys stay together. Repeat each group's mean on every row under both missing value rules. Compare a single group's
lags and differences bit for bit with the series methods in the
[visit example](../numerics/src/Axiotypic.DataFrames/README.md#compare-visits-within-each-participant).

For rolling counts, use groups `[A, B, A, C, B, A, A, B, C]` and values `[2, 10, NA, NA, 12, 4, 8, NA, NA]`. With a window
of 3, expect `[1, 1, 1, 0, 2, 2, 2, 2, 0]`. Compare random data with a scan that walks back from each row. Changing only
the dates must leave the counts unchanged.

For rolling sums and means, use the same input and window with a minimum of 2. Expect sums of
`[NA, NA, NA, NA, 22, 6, 12, 22, NA]` and means of `[NA, NA, NA, NA, 11, 3, 6, 11, NA]`. A window of the whole group must
give the grouped sum and mean bit for bit. A large value that leaves the window must leave no rounding error behind.

For running totals, use groups `[A, B, A, C, B, A, A, B, C]` and values `[2, NA, NA, NA, 10, NA, 5, NA, NA]`. With
`Missing.Omit`, expect `[2, NA, NA, NA, 10, NA, 7, NA, NA]`. By default, only the first row has a total. Compare random
data with a loop over each group's members. A total that overflows before a gap must throw, although by default the
grouped sum of the same values is missing.

For filling, use the same groups and values with a limit of 1. Forward, expect `[2, NA, 2, NA, 10, NA, 5, 10, NA]`.
Backward, expect `[2, 10, NA, NA, 10, 5, 5, NA, NA]`. C stays missing. A filled value must not start the limit again.
Fill an ordered category with an unused level and labels, then change the source and check that the result keeps both.

## Stage 3. Fit and reuse a model

**7. Fit a feature plan.** Start with the [two branches](data-frames.md#fit-a-recipe-on-training-rows).
A numeric branch can learn a mean from present training values and use the [existing scaler][scaler] on the filled
column. A text branch trims values before learning levels or checking declared ones. Fit a new
[design builder][builder] per training split. Pass the standardized hours to `Continuous` with its defaults and
the trimmed site to `Categorical` with explicit treatment coding. Leave out the intercept column because ridge
fits an intercept. Keep the feature layout and the learned state with the fitted object. Do not retain the input frame.

Test transformation without an estimator first. For the full fixture, the fill is 1 and the population scale is
`sqrt(4/5)`. Compare the two example rows against the hand calculation within `1e-12`. Require exact agreement for
the indicator values. Changing the source buffers after fitting must leave the fitted rules unchanged. Reject an
all-missing training column, a duplicate predictor name, a duplicate target role and two requests to scale the same
input. Test a constant column and a single observed value separately.

**8. Fit a predictor.** Use the same [split and evaluation rules][validation] as MachineLearning. Keep a frame entry
point in the adapter. If reusing the split machinery requires making an internal helper available, extract the
smallest shared operation and test that tensor and frame evaluation use identical row assignments with the same seed.
An estimator receives the encoded feature order and a separate target. Ridge already fits the intercept.

| Validation case | Expected behavior |
| --- | --- |
| Train on hours 0 and 2. Hold out 1000, then repeat with −1000. | Both fits have mean 1 and population scale 1. With identical training targets the fitted coefficients are identical. |
| Predict missing hours alone and beside 1000. | Both missing entries use 1. The prediction matches one made with an explicit 1 and the same site. |
| Site C occurs only in held-out data. | A learned vocabulary excludes C. Default scoring rejects it. A declared level C has a fixed position even if absent in training. |
| Swap input columns and remove score at prediction. | Predictions match bit for bit. Removing a required predictor instead reports its name. |
| Randomly reorder the source rows with their identifiers. | Reapplying a fixed split by identifier preserves membership. Join predictions to the original identifiers. |
| Several visits belong to one participant. | A split by participant must put all that participant's visits on the same side of a split. Test forward splits and a gap separately for time-dependent data. |

Compare the adapter to a manual loop over held-out indices. Run one and multiple workers on the same splits.
A row used only for validation must never affect means, category keys or feature selection. Reject a failure in
any fold. Never average only the successful fits.

**Check case 005 by hand.** Hold out the last row. At each site the training hours standardize to −1 and 1.
Their mean is zero at each site, so the slope for hours drops out of the equations for the intercept `a` and the
effect `b` of site B. The site means are 6 for A and 7 for B. With a ridge penalty of 1 and no penalty on the
intercept, the part of the loss that depends on these two coefficients is

```text
2(a − 6)² + 2(a + b − 7)² + b².
```

Setting both derivatives to zero gives `2a + b = 13` and `2a + 3b = 14`. Hence `b = 0.5` and `a = 6.25`.
Case 005 belongs to A. Its missing duration becomes the training mean of 1, which standardizes to zero.
Require its held-out prediction to equal 6.25 within `1e-12`. This also checks that the implementation leaves
the site indicator unscaled and applies the penalty only once.

**9. Persist the fitted object.** Follow [the saved file rules](saved-files.md#who-owns-the-schema). Embed Modeling's
existing schema. Reuse the fitted scaler's full state and the estimator's existing prediction format. Give the
composition a new versioned format. Reject unsupported steps, keys or comparers before writing. Test truncated files,
inconsistent dimensions, duplicate feature names, unknown versions, and size limits before allocation.

**Second release check.** Fit with the complete training fixture in C#, load in F# and predict from the two new
visits. Repeat with the languages exchanged. Verify bitwise equality to the original prediction, no need for the
target column, no access to the original source and no training rows in the file. Existing pipeline and design
files must still load. Keep a compatibility fixture under the rules for each format.

## Stage 4. Combine sources and grow beyond one frame

**10. Combine and reshape.** Support inner, left, full and right joins on one or more pairs of typed columns. Check types
and comparison rules within each pair before reading any values. Match and check uniqueness on the whole key,
including unmatched keys in the uniqueness check. A row with any missing part neither matches nor counts as
a duplicate. Keep the left key names. Count all output rows with checked arithmetic and stop at the caller's
row limit. Inner, left and full joins follow left order, then right order within a match. A full join adds
unmatched right rows in right input order after the left join rows.

A right join follows right order, then left order within a match. Keep each unmatched right row once in place.
Count matching pairs and unmatched right rows against the limit. Keep relationship checks, errors and both
source positions relative to the original inputs. Return positions on request. Use -1 for the absent side.

Keep the left spelling for matches. When a row occurs only on the right, copy each right key part into
the corresponding left column, including missing parts. In that case apply the append checks to each pair,
including unused levels, category order and value labels. Report conflicts by pair.

Use the same keys and relationship for `ReconcileKeys`. Return four owned row selections, two per input.
Select each row once in input order according to whether it has a match. Count inner join pairs in a checked
64-bit integer. Visit each group of matching right rows once, even if the left key repeats. Read only key
values. Allow overlapping non-key names and types that cannot store gaps. Test 46,341 identical keys on each
side. Reconciliation must count 2,147,488,281 pairs without building them. A join must reject that output.

Keep column types unchanged. Require a missing representation only for non-key columns that must store a gap.
Reject unsupported gaps and excessive row counts before allocating output positions or values.
Offer an explicit conversion that keeps unused levels, their order, comparison rules and value labels. Reject
a present integer reserved for NA, including in metadata. Test participant and visit together, conflicting
comparers, overlapping names and duplicate pairs. Require an explicit resolution for each name collision.
Verify an append preserves the selected order and a long-to-wide-to-long round trip preserves unique observations.

For a join by time, use minutes from one instant. Visits are `[(A,4), (B,5), (A,6), (A,9), (A,10), (C,6), (A,13)]` and
readings are `[(A,1), (B,4), (A,6), (A,6), (A,12)]`. With exact matches and a maximum age of 3 minutes, expect right
positions `[0, 1, 3, 3, -1, -1, 4]`. Compare random inputs with a loop over every reading. Check a reading one tick too
old, times with different offsets, times that go back on each side, and a matched row whose measurement is missing.

**11. Stream batches.** Bind once per enumeration and yield owned frames through
`IAsyncEnumerable<ReadOnlyDataFrame>`. Stop at the first error. Keep limits and source positions relative to
the entire input. Test cancellation before reading, within a batch and between batches. Stop early, retain
the first frame while reading the next and check that the caller still owns the reader or stream.

Measure peak live memory with a consumer that releases each batch. It should follow batch size for a fixed
schema and bounded field sizes. Fit a predictor once on separate training data. Compare predictions across
batch sizes, including a final batch where an entire predictor column is missing.

Use the following questions to decide which further changes to make.

| Need | Next experiment | Condition for adding it |
| --- | --- | --- |
| Read Parquet directly | Compare a typed column reader with [DuckDB and Import](data-frames-sources.md#parquet-and-json-lines). Check integer ranges, validity, decimal precision, time zones and buffer lifetimes. | It preserves the schema or reports each incompatible field. Shared memory must outlive the frame. |
| Read JSON records | Compare a streaming object reader with mapping typed records. Test missing properties, repeated names and explicit null. | A consumer needs record input that tagged frame JSON and record selectors do not cover. |
| Use sparse categories or text | Compare encoded columns with a small dense reference and [MachineLearning's sparse input][sparse]. | The user explicitly chooses sparse output. Combining branches cannot silently allocate a dense result. |

Leave database migrations, a SQL translator, a general distributed query engine and training on unbounded streams
outside this plan. A batch reader can bound import memory without making a whole-data operation incremental.

## Verification for each change

- Add tests in the owning family and exercise the C# and F# public calls. Use the [fast tests][fast] during
  development. Keep fixtures in memory where possible. Mark slow or external tests with the repository's test tiers.
- Check [public API baselines][api] and package boundaries. Keep new projects out of releases until their consumer
  checks pass. Verify ordinary .NET, Native AOT and the supported browser path for portable operations. A browser
  test should not require a database driver.
- Benchmark in Release with the same data before and after. Use a narrow table of one million rows and a wide
  table of ten thousand rows with 100 columns. Include 0%, 5% and 50% missing values. Compare with a hand-written
  typed loop. Record throughput, allocations, peak live memory, output size and correctness, including slower cases.
  Check that a projection does not copy value buffers and a typed read does not box every cell.
- At each release boundary run `dotnet build Axiotypic.slnx`, `dotnet test --solution Axiotypic.slnx` and
  `pnpm lint`. Check the examples against the implementation, then update the owning package guides and remove the
  proposal labels only for APIs people can install.

[frames]: ../numerics/src/Axiotypic.DataFrames/IReadOnlyDataFrame.cs
[lookup]: ../numerics/src/Axiotypic.Statistics.Modeling/FrameExtensions.cs
[source]: ../plot/src/Axiotypic.Plot/Source.cs
[scaler]: ../learning/src/Axiotypic.MachineLearning/Standardizer.cs
[builder]: ../numerics/src/Axiotypic.Statistics.Modeling/DesignMatrixBuilder.cs
[validation]: ../learning/src/Axiotypic.MachineLearning/README.md#validate-a-plan
[sparse]: ../learning/src/Axiotypic.MachineLearning/README.md#fit-features-that-are-mostly-zero
[fast]: ../CONTRIBUTING.md#run-the-fast-tests-while-you-work
[api]: ../CONTRIBUTING.md#public-api-baselines
