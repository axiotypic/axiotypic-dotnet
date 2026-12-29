# Reading numeric and text columns together

## What took longer

The input has one million records. Each has a 64-bit integer, a double and a site name from a cycle of 1,000.
This is different from a [single text column that switches to distinct names](../CsvText/README.md).

The [first comparison](README.md) changed only how the columns grew. Both versions already used blocks for the
site names. With blocks for the two numeric columns too, the reader allocated 46.71 MiB instead of 62.95 MiB.
The frame kept 24,040,648 bytes either way.

In separate processes, median read time rose from 126.30 to 130.36 ms. Median garbage collection pauses rose from
0.40 to 4.31 ms. Subtracting pauses from each read before taking the median gave 125.97 and 126.18 ms outside
pauses. In isolated reads the extra pauses accounted for less of the difference.

A diagnostic build sampled `GC.GetTotalPauseDuration()` and `GC.CollectionCount(2)` at the start of the import
session, before the first column froze and after the last one froze. In ten pairs of isolated reads, the original
reader had three generation 2 collections while reading rows and the block reader had two. Median pauses during
that phase totaled 2.94 and 5.26 ms. During the final copies, median pauses totaled 0.08 and 0.11 ms.
The measurements locate the extra pauses. They do not identify which objects the collector visited.

Changing the numeric block size alone did not fix the slowdown. In a trial of ten isolated pairs each,
4,096, 8,192 and 32,768 values per block took 1.2%, 2.9% and 2.9% longer than the original reader.

## What the CSV experiment changed

The experimental CSV reader enabled block growth for every bound column. The buffer waited until the first
split to allocate the list of blocks. Other import paths kept their growth policy. The experiment was reverted.

For a field without a custom converter, the CSV parser already produces the destination type. The experimental
reader passed that value straight to the buffer. This skipped the identity delegate and the extra length check
on the input. The buffer still checked the destination length, missing values and categories. A custom converter
still ran even when it returned the same type as its input.

The [results](mixed.csv) label the quiet and busy runs by machine load. The `long` suffix marks the longer
comparison. For rows with the `blocks` suffix, the baseline was the [first experiment](README.md). All other
rows use the original reader as the baseline. The `controls` rows cover other row counts, types and batch sizes.
The `current` columns describe the baseline and the `blocks` columns describe the experimental CSV reader.

## Results on a quiet machine

The allocation savings held. The earlier decrease in CPU time did not hold across the three ways of measuring
the reader. The machine was 92% to 94% idle in the five seconds before the runs. During the measurements,
the median idle time was 90% across one-second samples.

Both comparisons used four runs per mode. The first used 12 pairs of reads per run or 16 reads per version
in separate processes. The longer comparison used 40 reads per version per run in all modes. Both compared
the revised CSV reader with the original at `005ea1667`. Positive percentages mean the revised reader took longer.

| Mode | First elapsed time change | Longer elapsed time change | First CPU time change | Longer CPU time change |
| --- | ---: | ---: | ---: | ---: |
| Isolated reads | +1.3% | +1.4% | +0.9% | +0.2% |
| Repeated reads | -1.0% | -1.1% | -1.4% | -1.2% |
| Separate processes | +0.8% | +1.2% | +0.6% | +1.0% |

For isolated and repeated reads, the elapsed time columns give the median percentage change across pairs.
For separate processes, they give the median percentage change in total time per run. The CPU columns compare
totals for all threads in each process, then take the median change across runs.

The original reader was faster in all eight isolated runs. In the longer comparison, median read time rose from
128.60 to 130.71 ms. Median garbage collection pauses rose from 3.16 to 5.61 ms. After subtracting pauses from
each read, the median fell from 125.46 to 125.09 ms. Median allocation fell from 66,006,664 to 48,980,384 bytes,
a saving of 16.24 MiB. Both frames kept 24,040,648 bytes.

Compared with changing column growth alone, skipping the identity conversion cut median paired time by 1.9%
across 48 isolated pairs. It added 24 bytes per read.

The control runs also showed the effect of row count. Across 16 isolated pairs per size, the revised reader
took 4.0% longer at 524,288 rows and 3.0% less time at 750,000 rows. At 524,288 rows the original reader can
give the frame its numeric arrays without copying.

## Earlier results under load

The same machine was running other test suites throughout this follow-up. The results compare builds within
each run. Comparing milliseconds across the two experiments would include a large change in machine load.

In four runs of 12 isolated pairs each, median allocation fell from 66,006,664 to 48,980,384 bytes. This saves
16.24 MiB per read. The result kept 24,040,648 bytes in both builds. The version that changed only column growth
allocated 24 bytes less than the version that also skipped the identity conversion.

| Compared with the original reader | Change in elapsed time | Change in total CPU time | Range in CPU time across runs |
| --- | ---: | ---: | ---: |
| Isolated reads | -8.1% | -4.0% | -6.7% to -3.4% |
| Repeated reads | -7.1% | -2.6% | -12.6% to +0.6% |
| Separate processes | -15.0% | -2.0% | -6.5% to +1.8% |

The paired rows use the median percentage change in elapsed time across 48 pairs. Separate processes use the
median change in total elapsed time across four runs of 16 reads per version. CPU time includes all threads in
the process. Each CPU percentage compares the sum over all reads per version in a run. The table reports the
median and range of those four changes. Negative numbers mean less time with the CSV change.

In one pair of separate processes, total elapsed time rose by 55%. In another it fell by 43%. The direction
of the isolated CPU results was more consistent than the elapsed times.

A direct comparison with the version that changed only column growth gave mixed results. Across 24 pairs per
mode, elapsed time rose by 4.4% for isolated reads and fell by 7.5% for repeated reads. Total CPU time fell by
1.2% and 2.1%, respectively, as the median across two runs. The allocation savings are clear. These timings
alone cannot establish how fast the reader will run on an idle machine.

The same trade-off at exact array sizes still applies. At 1,048,576 rows the original reader can give the frame
both numeric arrays without copying. Blocks cost about 0.25 MiB more in that case.

## How to repeat the comparison

Use the SDK in `global.json` and the unchanged `../growth-before` checkout from the
[benchmark instructions](README.md#how-to-repeat-the-comparison). Make a separate copy for the CSV experiment.

```shell
git worktree add --detach ../growth-csv 005ea1667
```

Make the following changes only in `../growth-csv/numerics/src`. Start from the original revision so that
record mappings and database readers still use their original growth policy.

1. In `Axiotypic.DataFrames.Import/ColumnBuffer.cs`, have `GrowInBlocks()` set a Boolean flag. In `Append`,
   check that flag in place of `_blocks is not null`. Allocate the list lazily with `(_blocks ??= []).Add(_values)`.
2. In `Axiotypic.DataFrames.Csv/CsvInput.cs`, move the call to `GrowInBlocks()` out of `Pooled`. Call it on
   `input.Buffer` immediately after `field.CreateInput` in `ColumnReader.Visit`. Keep text sharing limited to
   the original two cases without a converter.
3. Add a Boolean parameter named `hasConversion` to the `CsvColumn<TSource, T>` constructor. Pass
   `field.HasConversion` at both call sites, including the one in `Pooled`. In `Stage`, insert the following
   branch immediately before `return input.Stage(value, cancellationToken);`.

```csharp
if (!hasConversion && value is T parsed)
{
    cancellationToken.ThrowIfCancellationRequested();
    return input.Buffer.Stage(parsed);
}
```

Run the following commands from the checkout with the benchmark files. The driver loads the CSV reader beside
each import library. The final argument supplies the baseline.

```shell
dotnet build ../growth-before/numerics/src/Axiotypic.DataFrames.Csv -c Release
dotnet build ../growth-csv/numerics/src/Axiotypic.DataFrames.Csv -c Release
dotnet publish numerics/benchmarks/ColumnGrowth/Run.cs -c Release -p:PublishAot=false -o artifacts/mixed-growth/driver
library=numerics/src/Axiotypic.DataFrames.Csv/bin/Release/net11.0/Axiotypic.DataFrames.Import.dll
before=../growth-before/$library
candidate=../growth-csv/$library
out=artifacts/mixed-growth/comparison
mkdir -p "$out"
for run in 1 2 3 4
do
  for pass in 1 2 3 4
  do
    step=$pass
    if [ "$((run % 2))" = 0 ]; then step=$((5 - pass)); fi
    case $step in
      1) mode=isolated; reads=12 ;;
      2) mode=repeated; reads=12 ;;
      3) mode=current; reads=16 ;;
      4) mode=blocks; reads=16 ;;
    esac
    file=$mode
    if [ "$step" -gt 2 ]; then file=separate-$mode; fi
    dotnet artifacts/mixed-growth/driver/Run.dll "$candidate" "$mode" mixed "$reads" "$run" "$before" \
      > "$out/$file-mixed-$run.csv"
  done
done
dotnet run --file numerics/benchmarks/ColumnGrowth/Summarize.cs -c Release -- "$out"
```

For the longer comparison, use a fresh output directory and set `reads=40` for every mode. To compare with the
version that only changed growth, use the [edited copy](README.md#how-to-repeat-the-comparison) as `before`.
For the controls, replace `mixed` with `csv` or `sizes` in both the command and output filename. Run each group
twice in `isolated` mode with eight pairs per run.
