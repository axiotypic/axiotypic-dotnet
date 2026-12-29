# Repeated text in a CSV column

[Run.cs](Run.cs) reads one million rows from a UTF-8 memory stream with a single `string` column. Each field is
the letter S and six digits, followed by a line feed. The repeated case cycles through 1,000 names. The distinct
case uses the row number. The mixed case switches from the cycle to the row number after 500,000 rows.

## Release results

These are medians of 120 reads per case and version on an Apple M3 Max with macOS 27.3.1, .NET 11.0.1 and SDK
11.0.101. Both readers used the default JIT settings. Each cell gives the original reader followed by the new one.

| Input | Time (ms) | Bytes allocated | Bytes kept by the frame |
| --- | ---: | ---: | ---: |
| 1,000 names | 77.48 to 65.82 | 64,854,272 to 24,967,512 | 48,000,440 to 8,040,440 |
| 1,000,000 distinct identifiers | 77.01 to 77.47 | 64,854,256 to 64,927,512 | 48,000,440 to 48,000,440 |
| Repeated, then distinct | 77.91 to 84.96 | 64,854,256 to 44,967,512 | 48,000,440 to 28,040,440 |

For distinct identifiers, the [agreed limits][limits] were 5% more time, 1 MiB more allocated and 1 MiB more kept.
Median time rose by 0.6%. The reader allocated 73,256 extra bytes and the frame kept the same number of bytes.

With 1,000 names the frame kept 39,960,000 fewer bytes, a saving of 83%. The mixed case took 9.1% longer and
kept 19,960,000 fewer bytes. Other jobs shared the machine, but the mixed case took longer in all three runs.

[limits]: https://github.com/axiotypic/axiotypic-dotnet/issues/1246#issuecomment-8184520371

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
thread and the estimated bytes the frame keeps.

To estimate the last figure, the driver measures managed memory after full collections before and after the read.
The input stays alive throughout. The second measurement also includes the frame. The timer excludes both collections,
input preparation and a check of every value against its input bytes.
