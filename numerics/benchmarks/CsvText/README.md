# Repeated text in a CSV column

[Run.cs](Run.cs) reads one million rows from a UTF-8 memory stream with a single `string` column. Each field is
the letter S and six digits, followed by a line feed. The repeated case cycles through 1,000 names. The distinct
case uses the row number. The mixed case switches from the cycle to the row number after 500,000 rows.
The random case makes the same switch but picks names at random with `Pcg64Dxsm` and seed 1246.

## Release results

These are medians of 120 reads per case and version on an Apple M3 Max with macOS 27.3.1, .NET 11.0.1 and SDK
11.0.101. Both readers used the default JIT settings. Each cell gives the original reader followed by the new one.

| Input | Time (ms) | Bytes allocated | Bytes kept by the frame |
| --- | ---: | ---: | ---: |
| 1,000 names | 78.16 to 60.19 | 64,854,288 to 16,450,312 | 48,000,440 to 8,040,440 |
| 1,000,000 distinct identifiers | 77.13 to 62.98 | 64,854,272 to 56,410,312 | 48,000,440 to 48,000,440 |
| Repeated, then distinct | 79.10 to 63.28 | 64,854,272 to 36,450,312 | 48,000,440 to 28,040,440 |
| Random names, then distinct | 77.54 to 70.12 | 64,854,272 to 36,450,312 | 48,000,440 to 28,040,440 |

For distinct identifiers, the [agreed limits][limits] were 5% more time, 1 MiB more allocated and 1 MiB more kept.
Median time fell by 18.4%. The reader allocated 8,443,960 fewer bytes and the frame kept the same number of bytes.

With 1,000 names the frame kept 39,960,000 fewer bytes, a saving of 83%. Both mixed cases saved 19,960,000 bytes.
Other jobs shared the machine. The new reader had a lower median time for every case in all three runs.

[limits]: https://github.com/axiotypic/axiotypic-dotnet/issues/1246#issuecomment-8184520371

## Why the mixed case took longer

The first reader with sharing (`017009217`) took 84.96 ms on mixed input, up 9.1% from 77.91 ms. It stopped
looking up names at row 501,760, just 1,760 rows after the switch to distinct identifiers.

The original run did not measure garbage collection pauses. In a repeat with 40 pairs of reads, the runtime
paused for a median of 32.09 ms without sharing and 42.09 ms with sharing. The rest of the read took 49.40 ms
and 44.95 ms, respectively. In that run, the extra pause time outweighed the time saved elsewhere. The timing
of collections depends on when the reader allocates memory and which objects are still live.

The reader still needs one reference per row even when many rows share a string. Previously, when the column
filled, the reader doubled the array and copied every reference. For example, adding row 524,289 copied all
524,288 earlier references just as the reader was allocating a new string for each row.

For text columns that use sharing, the reader now keeps full blocks of 16,384 references in place. Once it
knows the accepted row count, it copies the blocks into the final array. A batch that already has an array
of the right size can pass it straight to the frame.

In a separate comparison of 40 pairs with sharing in both readers, the blocks cut median pause time on mixed
input from 33.29 ms to 14.58 ms. Total time fell from 78.00 ms to 61.66 ms. Both frames kept 28,040,440 bytes.
Compare the two readers within each run. The runtime can schedule collections differently when the other reader
in the pair allocates more or less memory.

## What the reader keeps

Each column can hold up to 1,024 names and 65,536 UTF-16 code units in its lookup. Once the lookup fills, the reader
can still reuse the names it holds. The reader checks each block of 2,048 fields, excluding missing tokens. If fewer
than half reuse a name, it drops the lookup. The first block gives even a cycle of 1,024 names time to repeat.
Checking later blocks lets the reader stop when the input changes.

## How to repeat the comparison

From this checkout, build the original reader in a separate worktree at `b4c8079a5`. Pass its assembly to the driver.

```shell
git worktree add --detach ../csv-before b4c8079a5
dotnet build ../csv-before/numerics/src/Axiotypic.DataFrames.Csv -c Release -o artifacts/csv-before
dotnet run --file numerics/benchmarks/CsvText/Run.cs -c Release -- artifacts/csv-before/Axiotypic.DataFrames.Csv.dll
```

Run the last command three times and take the median of each measure across all reads for each case and version.
The driver loads both readers in one process. They share the same dependencies, schema and input. For each case,
the driver warms up both readers four times, then records 40 pairs of reads. It alternates which reader goes first.
Each output row gives the elapsed milliseconds for one call to `CsvFrames.ReadFrame`, the bytes allocated on the reading
thread, the estimated bytes the frame keeps and the milliseconds the runtime paused for garbage collection.
The driver measures pauses with `GC.GetTotalPauseDuration()`. To measure time outside pauses, subtract `pause_ms`
from `ms` on each row before taking the median.

To compare the two readers that share text, use `017009217` in place of `b4c8079a5` in a separate worktree.
Both versions use the current import library. Only the new CSV reader asks it to grow text columns in blocks.

To estimate how many bytes the frame keeps, the driver measures managed memory after full collections before and
after the read. The input stays alive throughout. The second measurement also includes the frame. Both timers
exclude these forced collections, input preparation and a check of every value against its input bytes.
