# Exchange a data frame with Python through Parquet

**Keep the two existing routes. A Parquet package of our own is not needed yet.** Every value in the test data survived
both routes in both directions when pyarrow did the Python part. The routes differ in what happens to an ordered
category:

- **The DuckDB route needs no Python.** It lost the levels, their order and the value labels. You can declare them again
  in .NET.
- **The Arrow route kept all three,** except for a table with no rows. It needs Python, or another tool, to turn the
  Arrow file into Parquet.

**Check whole-number IDs if a file has been through pandas.** Its default settings changed a large integer without an
error, and `ArrowFrame` then read the wrong number. [Use the Arrow types of pandas](#use-pandas-safely) instead.

## Choose a route

| You want to | Use |
| --- | --- |
| Read numbers, dates, decimals and text from Parquet in .NET | [DuckDB and Import](../../../docs/data-frames-sources.md#parquet-and-json-lines) |
| Read an ordered category from Parquet in .NET, without Python | DuckDB and Import. Declare the levels with `WithCategories` and attach the labels with `WithValueLabels`. |
| Write Parquet from .NET, without Python | DuckDB's `copy` command, as [Run.cs](Run.cs) does. Send the levels and labels separately. |
| Exchange levels and labels with Python | [Arrow files](../../src/Axiotypic.DataFrames.Arrow/README.md), with no Parquet step if both sides can use Arrow |
| Keep Parquet files and also exchange levels and labels | Arrow files between .NET and Python. Let pyarrow read and write Parquet with its default settings. |

## What changed

The [fixture](fixture.json) has five rows with IDs out of order, a leap day, the decimals 1.20 and -0.05, zeros and
gaps, 9007199254740993, and the levels low, medium, high and top. No row uses top. Three levels have a label. A second
table repeats these rows to fill 6,144 rows in three row groups, and a third has no rows.

Each start went out, came back and was compared with the original. "Python tool" is what read the Parquet file in Python
and wrote the next file. These results are the same for the fixture and for the table with three row groups.

| Start | Route | Python tool | Result | First step that changed something |
| --- | --- | --- | --- | --- |
| .NET | Arrow | pyarrow | 1.2 became 1.20 | `ArrowFrame` wrote the decimals with one scale |
| .NET | DuckDB | pyarrow | 1.2 became 1.20. Labels, levels and order lost. | The DuckDB table lost the labels. The Parquet file that DuckDB wrote lost the levels and their order. |
| Python | Arrow | pyarrow | Decimal precision went from 9 to 38 | `ArrowFrame` wrote the decimals with 38 digits |
| Python | DuckDB | pyarrow | Labels, levels and order lost | DuckDB read the category as text |
| Either | Arrow | pandas, defaults | **Large integers rounded, with no error.** Integers with gaps became `float64`. Labels lost. | From .NET, the same as with pyarrow. From Python, pandas read integers with gaps as `float64` and dropped the labels. |
| Either | DuckDB | pandas, defaults | **Rejected in .NET, after a silent change in pandas** | From .NET, the same as with pyarrow. From Python, pandas read integers with gaps as `float64` and dropped the labels. |
| Either | Either | pandas, with the schema | The same as pyarrow | The same as pyarrow |

From either start, pandas with its defaults is the step that rounds large integers.

Row order, gaps, dates, integers, floating-point numbers, text and the numeric values of the decimals never changed in
the routes with pyarrow. [results.csv](results.csv) lists each change to a property of a column, with the step, the
number of rows and one example. [schemas.csv](schemas.csv) shows the schema at each step.

**Declaring the levels works.** With the levels and labels in the import schema, the frame from DuckDB matched the
original in everything but the 1.2 that became 1.20.

### A table with no rows

- **pyarrow lost the levels without an error.** The column was still an ordered category, but with no levels. The labels
  stayed.
- **`ArrowFrame` lost the scale of the decimals.** It takes the scale from the values, and there were none.
  `decimal128(9, 2)` came back as `decimal128(38, 0)`. If you append rows later, set the type again.
- **pandas with its defaults lost the types** of the dates, decimals and categories. Both .NET readers then rejected the
  file.
- **DuckDB marked every column as required** in the Parquet file. pyarrow then reported that no column can have gaps.
  DuckDB does this for any column that has no gaps when it writes the file, in a table with rows too.

### Levels are not part of the Parquet type

pyarrow stores the levels in the dictionary pages of the file, which exist to save space. How the file was written
therefore decides which levels come back. Each row below wrote an ordered category in Python and read it with
`pq.read_table`:

| How pyarrow wrote it | Levels that came back |
| --- | --- |
| Default settings, even if every value is missing | low, medium, high, top |
| No rows | None |
| `use_dictionary=False` | **high, low**, still marked as ordered |
| Batches, each with its own levels | One list per row group. pyarrow then refused to write an Arrow file. |
| The same batches after `unify_dictionaries` | **high, low, medium**, still marked as ordered |

The wrong orders raise no error, so an ordinal analysis would use them. If the order matters, compare the levels with a
list that you keep outside the Parquet file.

### Values that .NET reserves for missing

`NaInt<int>` reserves 2147483647 and `NaInt<long>` reserves 9223372036854775807. We put each beside a real gap in a file
from Python. No route turned one into a missing value.

| Attempt | 2147483647 | 9223372036854775807 |
| --- | --- | --- |
| Same width, DuckDB or Arrow | Rejected | Rejected |
| Wider type in the import schema (DuckDB) | Kept, as `NaInt<long>` | Kept, as `NaInt<Int128>` |
| Wider type in Python (Arrow) | Kept, as `NaInt<long>` | Kept, as `NaValue<decimal>` |
| Column with no gaps, read as `int` or `long` | Kept | Kept |
| pandas with its defaults | Kept, as `double` | **Changed** to 9.223372036854776E+18, with no error |

The column with no gaps also survived when it started in .NET.

## Use pandas safely

**Whole numbers can change before the file is written.** By default, pandas stores a column of whole numbers with gaps as
`float64`. That type cannot hold every whole number above 2^53, which is 9007199254740992. In this study
9007199254740993 became 9007199254740992, so an ID could point to another record.

**`ArrowFrame` cannot detect this.** The file holds only the rounded number, so the frame opens without an error. If a
column of IDs arrives as floating-point numbers, go back to the source. The DuckDB route stopped at the first integer
column with gaps, but only because its import schema declared whole numbers.

To avoid it, keep the Arrow types when you read, and pass the schema when you write. The schema also keeps the value
labels, which pandas dropped with its defaults:

```python
import pandas as pd
import pyarrow as pa
import pyarrow.parquet as pq

schema = pq.read_schema("visits.parquet")
visits = pd.read_parquet("visits.parquet", dtype_backend="pyarrow")
visits.to_parquet("checked.parquet", schema=schema)
table = pa.Table.from_pandas(visits, schema=schema)  # to write an Arrow file instead
```

If you add or rename a column, change the schema to match. If you create the column in pandas,
[set its type](../../src/Axiotypic.DataFrames.Arrow/README.md#type-rules) at that point. This example cannot restore a
number that pandas has already rounded.

pandas 3 writes text as `large_string` by default. `ArrowFrame` reads it, both in a text column and in the levels of a
category. We also gave it a file that pandas wrote with its defaults, once with the file's own schema and once with
`string` in place of `large_string`. Both gave the same text.

## Would a direct adapter help?

The smallest case that no route covers is an ordered category in a Parquet file from pyarrow, read in .NET without
Python and without declaring the levels again:

```python
grades = pa.DictionaryArray.from_arrays(pa.array([2, 0]), pa.array(["low", "medium", "high", "top"]), ordered=True)
pq.write_table(pa.table({"grade": grades}), "grades.parquet")
```

DuckDB returns `high` and `low` as text. A direct reader could recover the levels from the dictionary pages, as pyarrow
does. It would have the same gaps: no levels for an empty table, and wrong ones for some files. A direct writer would
help only with labels and levels, which Arrow files already carry. Neither would remove the need to state the levels
somewhere else.

Reconsider a reader if someone has to load many files with ordered categories that they cannot describe in advance and
cannot run Python.

## Run it again

You need the .NET SDK that `global.json` names and [uv](https://docs.astral.sh/uv/). Run these from the root of the
repository, with a new or empty directory for the files:

```shell
dotnet run --file numerics/benchmarks/ParquetExchange/Run.cs -- start artifacts/parquet
uv run --project numerics/benchmarks/ParquetExchange numerics/benchmarks/ParquetExchange/exchange.py reply artifacts/parquet
dotnet run --file numerics/benchmarks/ParquetExchange/Run.cs -- reply artifacts/parquet
uv run --project numerics/benchmarks/ParquetExchange numerics/benchmarks/ParquetExchange/exchange.py compare artifacts/parquet
```

The last command writes `results.csv`, `schemas.csv` and `steps.csv` to the directory. It fails if one differs from the
copy here, so a new version of a tool shows what it changed. It also fails if a chain lacks a step and no error explains
why. [steps.csv](steps.csv) holds a hash of everything that each step recorded, so a change that the other two files do
not show still fails the comparison. If the change is right, copy the new files here and correct this page.

To check the comparison itself, run this after the last command. It changes one recorded value at a time, about 19,000
in all, and fails if a hash stays the same. It takes about a minute.

```shell
uv run --project numerics/benchmarks/ParquetExchange numerics/benchmarks/ParquetExchange/damage.py artifacts/parquet
```

Each step also writes what it holds as JSON. Both languages build the starting table from the text in `fixture.json`, so
neither depends on a Parquet or Arrow reader for the values it expects.

| Tool | Version |
| --- | --- |
| .NET runtime and SDK | 11.0.1 and 11.0.101 |
| DuckDB.NET.Data.Full, with DuckDB 2.0.1 | 2.0.1 |
| Apache.Arrow | 23.0.0 |
| Python | 3.14.6 |
| pyarrow | 27.0.0 |
| pandas | 3.1.2 |

We ran it on Linux x64. The solution does not include this study, so the normal build and tests need neither Python nor
DuckDB. The study does not cover times of day, time zones, nested columns, other Python tools such as Polars, or speed.
