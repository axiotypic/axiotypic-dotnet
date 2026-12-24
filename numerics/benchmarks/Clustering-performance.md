# Distance and clustering benchmarks

[ClusteringBenchmarks](Axiotypic.Numerics.Benchmarks/ClusteringBenchmarks.cs) generates eight
double-precision features per observation, using PCG64-DXSM with seed 823 and values in [−1, 1).
Setup generates the observations, computes the input distances for the four precomputed linkage
cases and allocates the output buffers for the distance benchmarks.

The measurements below used an Intel Core i9-14900K, Windows 11, .NET SDK 11.0.101 and .NET
11.0.1 x64. The run used one process on two performance cores, which `--affinity 1280` selects
on that processor. Leave that option out on another. BenchmarkDotNet ran one launch with three
warmup iterations and five measurement iterations, targeting 200 ms per iteration. These short
runs give an indication of scale. Machine load, CPU frequency and garbage collection can affect
timings.

## Results

Mean time in microseconds per call. Pairwise cases write n(n − 1)/2 distances.
Cross Manhattan writes a full n-by-n matrix, including the diagonal. Ward starts from observations
and includes Euclidean distance construction. The other linkage cases start from the same condensed
Euclidean distances and include the cost of copying them to protect the caller's data.

| Operation | 64 rows | 256 rows | 1,024 rows |
| --- | ---: | ---: | ---: |
| Pairwise Euclidean | 10.47 | 162.86 | 2,607.55 |
| Pairwise cosine | 8.26 | 102.66 | 1,520.77 |
| Pairwise correlation | 9.28 | 107.38 | 1,559.27 |
| Cross Manhattan | 32.82 | 532.22 | 8,464.66 |
| Single | 19.53 | 426.06 | 6,705.52 |
| Complete | 19.15 | 427.75 | 6,574.82 |
| Average | 19.37 | 429.23 | 7,081.98 |
| Weighted | 22.95 | 448.87 | 6,531.10 |
| Ward from observations | 35.39 | 704.25 | 10,288.87 |

The distance cases reported zero managed bytes allocated per call after warmup. Cosine and
correlation reuse pooled buffers for scaled rows and squared lengths, up to 8 MiB of workspace.
When it was added, reusing the rows made 1,024 rows of cosine distances about 19 times as fast
as scaling both rows for every pair.

Clustering allocated about 21,160 bytes per call at 64 rows, 281,000 at 256 and 4,269,000 at
1,024. At 1,024 rows, the 523,776 condensed distances alone require 4,190,208 bytes. The chain,
merge records, node identifiers and leaf order use space linear in the observation count.

The distance times come from earlier code, which summed one pair of rows at a time. With at least
eight rows on each side and 256 pairs, the current code copies up to 256 rows at a time to a pooled
buffer, and then each vector lane sums a pair of its own. Every sum still takes its terms in the
order of the columns, so the distances do not depend on the vector width. Smaller calls, rows too
long to copy, number types that `double` cannot represent exactly, and processors without vectors
use the earlier loop.

The linkage times come from an earlier loop, which looked at every observation in each step and
skipped the clusters that had already been joined. The current loop keeps a list of the clusters
that remain and reads only their distances. The list takes eight more bytes per observation.

## Reproduce

Run from the repository root.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*ClusteringBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 200 --inProcess --affinity 1280 `
    --artifacts BenchmarkDotNet.Artifacts/ClusteringBenchmarks
```
