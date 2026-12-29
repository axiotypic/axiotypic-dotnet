# Stopping serial tree preparation

The trainer checks for cancellation before each column sort and each chunk of rows it encodes. A request inside
either operation lets that operation finish. With one worker on 65,536 rows, a stop in the first sort saved 11
sorts. A stop in the first chunk saved 19 chunks.

I compared [the original loops](https://github.com/axiotypic/axiotypic-dotnet/blob/953f2f42e9ebee2cb8b912403a849348c143e6be698dce29cbc013b1253d856a/learning/src/Axiotypic.Learning.Trees/BinnedColumn.cs)
with the [two new checks](../../src/Axiotypic.MachineLearning.Trees/BinnedColumn.cs). I repeated the
[boosted tree trial](README.md#boosted-trees) on the same machine with Release JIT, default runtime settings,
the same data generator, 12 columns, a 20% holdout and seeds 84801 through 84812. I added a 1,024-row case
with 16 leaves per tree. Both loops run serially at that size even with a limit of four workers.

## Work after a request

I used the [original probes](probe.patch) in separate copies of both builds, with the trial checks off.
The first call to `MakeColumn` or `EncodeRows` requests cancellation on entry, after any check.
The counts include the triggering operation. The times run from the request to the caller catching the
exception. Each cell gives the original result followed by the new one. Times are medians of 12 runs.

| Rows | Worker limit | Sorts finished | Sort wait (ms) | Chunks finished | Encoding wait (ms) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1,024 | 1 | 12 / 1 | 1.333 / 1.937 | 1 / 1 | 0.609 / 1.845 |
| 1,024 | 4 | 12 / 1 | 1.121 / 1.150 | 1 / 1 | 1.241 / 0.784 |
| 8,192 | 1 | 12 / 1 | 4.774 / 0.914 | 3 / 1 | 0.791 / 1.961 |
| 8,192 | 4 | 1–2 / 1–2 | 0.416 / 0.458 | 1–2 / 1–2 | 0.314 / 0.290 |
| 65,536 | 1 | 12 / 1 | 29.326 / 2.495 | 20 / 1 | 2.755 / 0.226 |
| 65,536 | 4 | 1 / 1 | 2.610 / 2.467 | 1 / 1 | 0.251 / 0.168 |

The serial loops started no further units with the checks. The parallel loops stayed the same. Another worker
could already have passed its check when the first worker requested cancellation. The ranges give the smallest
and largest counts observed. Doing less work did not always shorten the wait. For example, on 8,192 rows one
worker skipped two chunks but the median caller wait increased by 1.17 ms.

All 288 requests threw with the caller's token. No call returned a model or published a starting prediction or
completed tree. After every stop, a fresh call on the same inputs reproduced the original result.

## Uninterrupted fits

I measured unmodified builds without probes. For each size and worker limit I ran three warm-up pairs, then
12 pairs of fits with and without a progress monitor. I alternated which fit ran first. No reader polled the
monitor. These are the medians of elapsed time and process allocation during the synchronous fit.

| Rows | Limit | Monitor | Original (ms) | New (ms) | Original bytes | New bytes |
| ---: | ---: | --- | ---: | ---: | ---: | ---: |
| 1,024 | 1 | No | 7.02 | 7.04 | 370,392 | 370,456 |
| 1,024 | 1 | Yes | 7.00 | 7.10 | 371,112 | 371,176 |
| 1,024 | 4 | No | 4.81 | 4.94 | 370,456 | 370,456 |
| 1,024 | 4 | Yes | 4.62 | 5.96 | 371,176 | 371,112 |
| 8,192 | 1 | No | 10.98 | 10.61 | 2,244,224 | 2,244,224 |
| 8,192 | 1 | Yes | 10.88 | 10.65 | 2,244,944 | 2,245,200 |
| 8,192 | 4 | No | 20.60 | 8.66 | 2,287,324 | 2,285,096 |
| 8,192 | 4 | Yes | 28.56 | 9.02 | 2,284,656 | 2,286,412 |
| 65,536 | 1 | No | 79.61 | 81.80 | 17,064,408 | 17,064,408 |
| 65,536 | 1 | Yes | 81.32 | 82.16 | 17,067,176 | 17,071,284 |
| 65,536 | 4 | No | 56.04 | 93.97 | 17,439,720 | 17,433,744 |
| 65,536 | 4 | Yes | 57.80 | 96.15 | 17,451,952 | 17,431,060 |

Other jobs shared the machine. The original build ran first. Even where both loops used the unchanged parallel
path, the median went down on 8,192 rows and up on 65,536 rows. These runs cannot isolate the cost of two checks.
Allocation includes runtime activity on other threads.

For each size and seed, all predictions, held-out row indices, scores from round zero onward, completed rounds
and retained tree counts agreed byte for byte across builds, worker limits, monitor settings and retries.

## Repeat the comparison

From the repository root, use a new temporary directory. The copies differ only in `BinnedColumn.cs`.
The first two runs measure full calls. The next two add probes for the deterministic cancellation checks.

```sh
set -e
study=learning/benchmarks/Cancellation
bins=learning/src/Axiotypic.Learning.Trees/BinnedColumn.cs
tmp=$(mktemp -d)
for variant in before after; do
  root="$tmp/$variant"
  mkdir "$root"
  git archive 953f2f42e9ebee2cb8b912403a849348c143e6be698dce29cbc013b1253d856a | tar -x -C "$root"
  git archive 7f612be8 "$study" | tar -x -C "$root"
done
git archive 7f612be8 "$bins" | tar -x -C "$tmp/after"
for variant in before after; do
  dotnet run --file "$tmp/$variant/$study/Run.cs" -c Release -- "$variant" "$tmp/results"
done
for variant in before after; do
  root="$tmp/$variant"
  (cd "$root" && git apply --include=learning/src/Axiotypic.Learning/DenseData.cs \
    --include="$bins" -) < "$study/probe.patch"
  dotnet run --file "$root/$study/Run.cs" -c Release -- "$variant-stop" "$tmp/results"
done
echo "$tmp/results"
```

Append `smoke` after `"$tmp/results"` on both run lines for a single seed. The [driver](Cases.cs) checks the
serial counts in both builds without testing elapsed time. To see the new check fail on the original loops,
omit the line that extracts `"$bins"`. The first stop then reports 11 extra column starts. Keeping only the
column check instead reports two extra chunk starts on 8,192 rows.

The four CSV files use the [original fields](README.md#repeat-the-measurements). Group by size, worker
limit and case for full calls. For cancellations group by size, worker limit and stop point. Exclude `retry`
from the timing tables. Use `caller` for the wait and the `Done` counts in `work` for finished units.
