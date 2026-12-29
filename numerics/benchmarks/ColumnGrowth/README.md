# Growing import columns in blocks

Blocks reduced temporary allocations for large columns whose final length the reader did not know. The speed
difference depended on the input. This first experiment changed only the growth policy in a copy of revision
`005ea1667`. The [CSV follow-up](Mixed.md) also tested skipping a conversion that returns its input unchanged.
Both experiments used separate builds. The library still grows only shared CSV text columns in blocks.

[Download the results for all row counts and import paths](growth.csv). In the CSV, `current` denotes the
original reader and `blocks` denotes the experiment. A batch size of zero means a single frame. The allocation
and retained memory columns give bytes. The original comparison ran before the driver recorded CPU time.

## One million input rows

These results use an Apple M3 Max, macOS 27.3.1, .NET 11.0.1 and SDK 11.0.101 in Release with the default JIT
settings. The allocation column gives the current reader followed by the reader with blocks. Both versions kept
the same median number of bytes in each of the results below.

Negative percentages mean faster reads with blocks. The first two time columns give the median change across
32 pairs of reads. The last column gives the median change in total time across four pairs of processes that each
timed 16 reads. A blank means the case was outside that follow-up.

| Input | Allocated MiB | Isolated time | Repeated time | Separate processes |
| --- | ---: | ---: | ---: | ---: |
| CSV with a text converter | 61.85 to 53.73 | -13.4% | -9.6% | -8.4% |
| SQLite text | 61.78 to 53.66 | -5.7% | -4.2% | -2.1% |
| CSV plain text | 15.69 to 15.69 | +0.6% | -0.2% |  |
| CSV Boolean | 3.03 to 2.01 | +0.2% | -1.0% |  |
| CSV integer | 11.89 to 7.83 | +1.3% | +0.8% |  |
| CSV double | 23.70 to 15.58 | -0.9% | -1.1% |  |
| CSV decimal | 47.33 to 31.08 | -0.6% | -1.7% | -1.9% |
| CSV optional decimal | 70.96 to 46.59 | -1.7% | -2.6% |  |
| CSV mixed columns | 62.95 to 46.71 | +3.3% | +0.8% | +3.8% |
| SQLite 64-bit integer | 23.63 to 15.51 | -0.4% | -0.7% |  |
| SQLite double | 23.63 to 15.51 | -0.3% | -0.3% |  |
| SQLite mixed columns | 109.05 to 84.68 | +1.0% | +0.6% |  |
| Iterator of integers | 11.82 to 7.76 | -17.1% | -11.5% | +1.9% |
| Iterator of doubles | 23.63 to 15.51 | +5.1% | -1.8% | +1.3% |
| Iterator of decimals | 47.26 to 31.01 | +4.8% | -6.7% | -13.8% |
| Iterator of optional decimals | 70.89 to 46.52 | +3.4% | -5.6% | -6.7% |
| Iterator of text | 23.63 to 15.51 | +1.3% | -12.0% | -21.4% |
| Iterator with mixed columns | 70.90 to 46.53 | +3.9% | -11.7% | -12.7% |
| Integer array | 3.82 to 3.82 | +1.9% | -0.6% | -21.7% |
| Integer with rejection report | 22.87 to 18.37 | -1.7% | -4.1% |  |
| Asynchronous integer sequence | 11.82 to 7.76 | -4.2% | -3.1% |  |

For CSV text with an identity converter, median isolated read time fell from 77.88 to 67.07 ms. Median time in
garbage collection pauses fell from 31.87 to 22.78 ms. For SQLite text, read time fell from 224.12 to 211.62 ms
and pauses fell from 32.39 to 23.24 ms. Both paths create strings while reading. Record selectors can return
references to strings that were already in memory.

All four pairs of separate processes favored blocks for converted CSV text, decimal iterators and text iterators.
Isolated reads gave no such gain for decimal or text iterators. SQLite text gained less in separate processes.
For CSV with three columns, the separate runs all took longer with blocks despite the savings on the two numeric
columns. This case differs from the earlier test of repeated and distinct names within a single column.

The apparent speedup for integer iterators disappeared in separate processes. Even the integer array control,
which never grows, took 43% and 51% less time with the experimental build in two process pairs. The other two
pairs differed by under 3%. Those swings limit what the timings tell us about the cost of growth alone.

A strict read reserves the length of an array up front. An integer column allocated 3.82 MiB from an array and
7.76 MiB from an iterator with blocks. Batches of 4,096 rows never crossed the threshold. At 65,536 rows the first
batch allocated about 64 KiB more for integers and 128 KiB more for doubles and 64-bit integers. Later full batches
start with the previous size and can pass the array straight to the frame.

## Why one more row can change the result

At 65,536 rows the current reader can use the last array as the finished decimal column. At 65,537 rows it
allocates room for 131,072 values and then shrinks that array. The reader using blocks needs one more block
and a final copy. These are isolated reads of a decimal iterator.

| Rows | Current MiB | Blocks MiB | Change in time |
| ---: | ---: | ---: | ---: |
| 65,535 | 3.00 | 2.25 | +0.8% |
| 65,536 | 2.00 | 2.25 | +7.4% |
| 65,537 | 5.00 | 2.50 | -9.1% |
| 100,000 | 5.53 | 3.53 | -5.0% |
| 1,048,576 | 32.00 | 32.25 | +4.6% |
| 1,048,577 | 80.00 | 32.50 | -3.8% |

The four isolated runs agreed on the direction at 65,536 and 65,537. Other short reads varied enough that
even unchanged cases sometimes differed by more than 5%. Compare the allocation counts and the range across
runs before drawing conclusions from small changes in time. The measurements cover in-memory sources on one
machine. They do not include disk or network delays.

## What changed

The original [column buffer](../../src/Axiotypic.DataFrames.Import/ColumnBuffer.cs) doubles a full array, then
resizes it to the accepted row count. [CSV text sharing](../CsvText/README.md) already uses blocks for plain
text. The comparison extends the same block size to any column that needs more room once it holds 16,384 values.
The reader keeps each full array and copies all values to the final array once it knows the row count. Both
versions can give the frame an array of the right size without a copy if the column never split into blocks.

## How to repeat the comparison

Keep the benchmark files in this checkout. Create two copies of the original revision from the repository root.

```shell
git worktree add --detach ../growth-before 005ea1667
git worktree add --detach ../growth-candidate 005ea1667
```

In `../growth-candidate`, apply only this change to `Append` in
`numerics/src/Axiotypic.DataFrames.Import/ColumnBuffer.cs`. Leave `../growth-before` unchanged.

```diff
-            if (_blocks is not null && _values.Length >= BlockSize)
+            if (_values.Length >= BlockSize)
             {
-                _blocks.Add(_values);
+                (_blocks ??= []).Add(_values);
```

From this checkout, build both libraries and the driver. Use a fresh output directory for each comparison.

```shell
dotnet build ../growth-before/numerics/src/Axiotypic.DataFrames.Csv -c Release
dotnet build ../growth-candidate/numerics/src/Axiotypic.DataFrames.Csv -c Release
dotnet publish numerics/benchmarks/ColumnGrowth/Run.cs -c Release -p:PublishAot=false -o artifacts/column-growth/driver
library=numerics/src/Axiotypic.DataFrames.Csv/bin/Release/net11.0/Axiotypic.DataFrames.Import.dll
before=../growth-before/$library
candidate=../growth-candidate/$library
for run in 1 2 3 4
do
  for pass in 1 2
  do
    mode=isolated
    if [ "$(((run + pass) % 2))" = 1 ]; then mode=repeated; fi
    for group in large medium edges
    do
      dotnet artifacts/column-growth/driver/Run.dll "$candidate" "$mode" "$group" 8 "$run" "$before" \
        > "artifacts/column-growth/$mode-$group-$run.csv"
    done
  done
done
for run in 1 2 3 4
do
  for pass in 1 2
  do
    version=current
    if [ "$(((run + pass) % 2))" = 1 ]; then version=blocks; fi
    dotnet artifacts/column-growth/driver/Run.dll "$candidate" "$version" focus 16 "$run" "$before" \
      > "artifacts/column-growth/separate-$version-$run.csv"
  done
done
dotnet run --file numerics/benchmarks/ColumnGrowth/Summarize.cs -c Release -- artifacts/column-growth
```

[Run.cs](Run.cs) loads each import library with its own copy of the same CSV reader. Both use the same .NET runtime,
frame types, SQLite provider and input. The driver reverses the case order and which version loads first on even
runs. It warms up each reader four times per case, then records eight pairs. Each pair switches which version
goes first. The driver checks every value after each read. It also checks batch lengths and the source indices
and rejection counts for reporting reads.

[Sources.cs](Sources.cs) builds the following inputs for 100,000 and 1,000,000 rows. The `edges` group also tests
integer and decimal iterators and CSV doubles at ten row counts between 4,096 and 1,048,577.

- CSV reads a UTF-8 memory stream. Plain text cycles through 1,000 site names. The converted text case uses an
  identity converter, which bypasses text sharing. Optional decimals have one blank in every ten rows.
- Record mappings read an array with a known length, an iterator that hides its length or an asynchronous sequence.
  Text selectors reuse existing strings. The reporting case rejects every tenth row for a missing integer.
- A SQLite reader selects rows in key order from an in-memory table. The timer includes creating the command,
  reading the results and disposing the reader. It excludes populating the table.
- Mixed columns hold a 64-bit integer, a double and a site name. Batch reads keep all frames for verification.
  The memory estimate for batches covers their combined results. A streaming consumer can release earlier frames.

The driver prepares inputs and mappings before it starts the timer. It measures elapsed time, garbage collection
pauses and managed bytes allocated on the reading thread. It checks that the in-memory asynchronous calls complete
synchronously so that counter covers the read. It excludes native SQLite allocations. The driver also records
process CPU time for the CSV follow-up.

In `isolated` mode, the driver forces full collections outside the timer before and after a read. The change in
live managed memory estimates what the result keeps. In `repeated` mode, the driver lets the runtime schedule all
collections. Each version can then affect when the next one pays for a collection. Both modes exclude startup.

The follow-up group, `focus`, runs each version in a separate process. It repeats eleven million-row cases with
twelve warmups and sixteen measured reads. These reads also leave collection timing to the runtime. Each version
now bears the cost of its own collections. The two processes can still see different loads on the machine.

[Summarize.cs](Summarize.cs) combines the readings in `measurements.csv` and writes `summary.csv`. It divides each
time with blocks by its paired time with the current reader, subtracts one and multiplies by 100. The median gives
`paired_pct`. The four run medians span `min_run_pct` to `max_run_pct`. The `run_total_pct` column uses the same
formula on the total time per version in each run, then takes the median across runs. For separate processes,
compare the totals of sixteen reads. There the pair number only matches positions in the two processes. The other
measures are medians per version, except for the CPU percentages, which compare totals as in the [follow-up](Mixed.md).
