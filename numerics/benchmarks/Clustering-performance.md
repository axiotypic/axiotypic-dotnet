# Distance and clustering benchmarks

[ClusteringBenchmarks](Axiotypic.Numerics.Benchmarks/ClusteringBenchmarks.cs) generates eight double-precision features
per observation, using PCG64-DXSM with seed 823 and values in [−1, 1). Setup generates the observations, computes the
input distances for the four precomputed linkage cases and allocates the output buffers for the distance benchmarks.

The measurements below used an Intel Core i9-14900K, Windows 11, .NET SDK 11.0.101 and .NET 11.0.1 x64. The run used one
process on two performance cores, which `--affinity 1280` selects on that processor. Leave that option out on another.
BenchmarkDotNet ran one launch with three warmup iterations and five measurement iterations, targeting 200 ms per
iteration. These short runs give an indication of scale. Machine load, CPU frequency and garbage collection can affect
timings. Most of the times predate the current code, as the notes after the table say.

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

Clustering allocates about 21,700 bytes per call at 64 rows, 283,000 at 256 and 4,276,000 at 1,024. At 1,024 rows, the
523,776 condensed distances alone require 4,190,208 bytes. The chain, row offsets, list of clusters, merge records, node
identifiers and leaf order use space linear in the observation count.

The distance times come from earlier code, which summed one pair of rows at a time. With at least eight rows on each
side and 256 pairs, the current code copies up to 256 rows at a time to a pooled buffer, and then each vector lane sums
a pair of its own. Every sum takes its terms in the same order as for a single pair, so the distances do not depend
on the vector width. Smaller calls, rows too long to copy, number types that `double` cannot represent exactly, and
processors without vectors use the earlier loop.

The linkage times come from an earlier loop, which looked at every observation in each step and skipped the clusters
that had already been joined. The current loop keeps a list of the clusters that remain and reads only their distances.

## Reproduce

Run from the repository root.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*ClusteringBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 200 --inProcess --affinity 1280 `
    --artifacts BenchmarkDotNet.Artifacts/ClusteringBenchmarks
```

## Cancellation during clustering

**Check during distance work and long searches.** Waiting until the next merge took a median 30.00 ms during
distance construction on 2,048 rows with 64 features. Checking every 128 left rows within each block of right
rows cut that wait to 0.46 ms. A single search on another input made 2,048 scans before the first merge.
Checking every 32 scans cut the median wait from 4.34 ms to 0.07 ms with precomputed distances.

For each pair of rows i < j, call i the left row and j the right row. The distance calculation takes a block
of right rows and visits the left rows that pair with them. Once distances are ready, one scan finds the
nearest neighbor of one cluster among the remaining clusters. A search repeats scans until two clusters choose
each other. Only then does the algorithm merge them and update distances to the new cluster.

The original study suggested these checks. The [comparison of the cancellation overloads](#cancellation-overloads)
tests them in the library.

- **Construct distances.** Check before allocating the output and at each block of right rows. On wide data add a
  check every 128 left rows within a block. A whole block still took up to 6.91 ms here. The extra check makes
  sense if callers need a shorter wait. These runs cover the vectorized Euclidean path.
- **Copy and validate.** Check between chunks of 262,144 doubles (2 MiB) in each pass. Check again before setting
  up the cluster slots. A single array allocation can still delay a stop.
- **Find a pair.** Check before each merge and after every 32 unsuccessful scans in the same search. On ordinary
  inputs the first pair took two or three scans. On the long chain, checking before every scan saved only 31
  more scans than checking every 32. No measurement here calls for a check inside a scan.
- **Update and order.** Let a single merge update finish and check before the next merge. Check before sorting the
  merges and again before returning the tree. With checks every 32 scans, the longest gap on the precomputed
  chain had a median of 0.11 ms, including any update it spanned. The largest median for final ordering was
  0.12 ms. Revisit both decisions for larger trees or a tighter latency requirement.

The study changes no library API. The timings give no upper bound for other workloads.

### Measured stops

Each cell gives the median **microseconds from request to catch** across nine separate calls. The driver requests
a stop at the start of the second block of right rows, the second copy or validation chunk, or scan 33 of the
first search. The three policies are defined under [Inputs and checks](#inputs-and-checks).

| Case | Call | Request | Merges | Batches | Fine |
| --- | --- | --- | ---: | ---: | ---: |
| large | Fit | Build | 6872.3 | 392.9 | 94.5 |
| wide | Fit | Build | 30004.9 | 1394.2 | 464.9 |
| wide | FromDistances | Copy | 1162.6 | 43.8 | 48.2 |
| wide | Fit | Validate | 801.5 | 124.7 | 125.7 |
| wide | FromDistances | Validate | 765.0 | 114.1 | 115.0 |
| chain | Fit | Search | 4282.7 | 74.2 | 11.6 |
| chain | FromDistances | Search | 4338.2 | 73.1 | 11.0 |

With precomputed distances the batch policy detected the request during the long search after 65.2 µs. The caller
caught it after 73.1 µs. On a second launch the caller waited 71.7 µs in that case and 466.2 µs with fine checks
during construction on wide observations.

The work saved follows from where each run stopped.

- During construction, waiting for the first merge completed all distances and validation. The batch policy
  stopped before block three and avoided 1,965,312 pairs. The fine policy stopped 128 left rows into block two
  and avoided 2,030,720 pairs. Both skipped validation. All three policies skipped every merge.
- During copying or validation, both chunked policies skipped the last six chunks of that pass, or 1,571,840
  distances. Stopping during copying also skipped the entire validation pass.
- During the long search, the merge policy finished the first update. The other two stopped before scans 65 and
  34 respectively. They left 6,068 and 6,099 of the tree's 6,132 scans unstarted and skipped all 2,047 updates.

All 378 recorded stops in each launch threw with the requested token. All complete runs matched the reference
tree, including the cases with ties. Every input comparison passed.

### Time and memory

Times are medians in microseconds from the first launch. The total and allocated bytes on the calling thread
come from the original library. The phases come from a separate trace, so their times need not add to the total.
The distance phase includes allocation and either construction (`Fit`) or copying (`FromDistances`).

Setup initializes the slots, chain and merge records. Search includes all scans. Order includes sorting, relabeling
and walking the tree for leaf order. In the tables below, From means `FromDistances`.

| Case | Call | Total | Bytes | Distances | Validate | Setup | Search | Update | Order |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| small | Fit | 77.7 | 21,720 | 44.8 | 5.5 | 0.1 | 12.1 | 12.9 | 8.1 |
| small | From | 30.1 | 21,720 | 1.6 | 5.0 | 0.2 | 9.7 | 12.4 | 8.4 |
| ties | Fit | 986.7 | 282,840 | 535.8 | 21.9 | 0.6 | 89.8 | 171.1 | 31.0 |
| ties | From | 270.0 | 282,840 | 18.1 | 21.8 | 0.4 | 89.2 | 173.5 | 28.7 |
| large | Fit | 19558.5 | 16,941,272 | 5905.6 | 1163.6 | 4.1 | 7626.8 | 5979.8 | 117.2 |
| large | From | 14326.9 | 16,941,272 | 548.7 | 888.2 | 3.7 | 7912.4 | 5815.7 | 79.8 |
| wide | Fit | 45981.7 | 16,941,272 | 29242.3 | 888.4 | 4.5 | 7830.0 | 6023.2 | 101.7 |
| wide | From | 15655.6 | 16,941,272 | 402.2 | 888.2 | 3.6 | 7874.3 | 5735.2 | 43.8 |
| chain | Fit | 21305.7 | 16,941,272 | 3580.8 | 886.6 | 4.1 | 8565.7 | 6353.8 | 51.2 |
| chain | From | 18108.0 | 16,941,272 | 401.9 | 879.1 | 3.4 | 9472.7 | 7236.5 | 50.3 |

With precomputed distances, the longest search had a median of 29.8 µs on the large random input and 4,425.1 µs
on the chain. The two cases took 6,047 and 6,132 scans in total. Similar totals hide the difference in how many
scans can occur between merges.

### Check cost and gaps

The first four time columns give median microseconds for complete calls without cancellation in the temporary
build. Off runs the same hooks and chunked loops with the cancellation test disabled. The last three columns
give the median of the longest gaps in each trace. These gaps estimate how long work could continue between
checks. They exclude the cost of throwing and catching an exception.

| Case | Call | Off | Merges | Batches | Fine | Merge gap | Batch gap | Fine gap |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| small | Fit | 82.7 | 82.0 | 79.9 | 82.0 | 50.5 | 41.6 | 41.6 |
| small | From | 35.5 | 35.3 | 35.1 | 35.8 | 8.4 | 8.4 | 8.4 |
| ties | Fit | 873.7 | 842.3 | 851.2 | 843.6 | 558.2 | 528.5 | 421.5 |
| ties | From | 320.7 | 322.8 | 322.0 | 320.3 | 40.1 | 28.7 | 28.7 |
| large | Fit | 20225.5 | 19923.8 | 21084.5 | 20822.6 | 7070.4 | 1244.4 | 160.8 |
| large | From | 15132.6 | 15238.8 | 14890.2 | 15582.8 | 1733.5 | 143.5 | 143.5 |
| wide | Fit | 44105.9 | 43964.8 | 44277.8 | 43694.5 | 30138.1 | 6832.3 | 489.3 |
| wide | From | 15142.1 | 15094.6 | 15817.0 | 15315.3 | 1282.0 | 111.1 | 111.1 |
| chain | Fit | 19845.7 | 20983.8 | 20977.2 | 20841.0 | 4471.5 | 801.2 | 116.5 |
| chain | From | 18544.4 | 17246.5 | 16862.7 | 19052.4 | 4431.1 | 111.4 | 111.2 |

The largest single gaps across the traces were 30.52 ms, 6.91 ms and 0.72 ms respectively. On the wide `Fit`
case, enabling batch checks changed the median complete time from 44.11 ms to 44.28 ms. On the eight-feature
large `Fit` case it rose from 20.23 ms to 21.08 ms. Some medians fell. The variation between calls and the
shared instrumentation limit what these differences say about the cost of a direct token check.

### Inputs and checks

The study uses Euclidean distances and average linkage on both paths. This lets the two calls produce the same
tree. Ward linkage requires observations. Each case starts with the same seed and generator as the benchmarks
above. The last two cases replace the generated values.

| Case | Rows | Features | Values |
| --- | ---: | ---: | --- |
| small | 64 | 8 | Uniform in [−1, 1) |
| large | 2,048 | 8 | Uniform in [−1, 1) |
| wide | 2,048 | 64 | Uniform in [−1, 1) |
| ties | 256 | 8 | Every feature of row i equals i modulo 8 |
| chain | 2,048 | 1 | Row i equals i(2n − i − 1)/2, starting at i = 0 |

In the chain case the gaps between consecutive points decrease from 2,047 to 1. Starting at row zero, each
successive nearest neighbor lies to the right until the last two rows choose each other. The probe requires
2,048 scans before the first merge. The ties case gives 32 copies of each of eight distinct rows.

The budget is 64 MiB for live arrays in a case. The driver reserves 8 MiB for the tree, scratch space and
measurements. It checks the rest against the observations and three distance arrays before allocating them.
At 2,048 rows each condensed array holds 2,096,128 doubles. The input, its comparison copy, the working array and
the widest observations together use 48.98 MiB. The budget excludes the runtime and garbage awaiting collection.

[ClusteringTrial](Axiotypic.Numerics.Benchmarks/ClusteringBenchmarks.cs) generates observations and precomputes
distances outside the timers. Each `Fit` call still builds its own distances. Each `FromDistances` call makes a
private copy. The original build saves one reference tree per case. Every complete call on either path must match
the ordered child pairs, counts, height bits and leaf order. After each complete or canceled call the driver checks
the bits of every supplied distance.

The temporary build compares three policies. Each includes the checks of the previous one.

- **Merges** checks before building or copying distances, before each merge, before final ordering and before return.
- **Batches** also checks at the start of each block of up to 256 right rows, for each 262,144 distances copied or
  validated, before setting up cluster slots and before scans 1, 33, 65 and so on within each merge.
- **Fine** also checks every 128 left rows within a distance block, before every scan and before each merge update.

The driver discards three warmup trials and records nine per case and path. It rotates the order of the policies.
A separate complete call records timestamps. For a stop trial the same thread calls `Cancel()` just after the
selected check location. It records when a check first detects the request and when the caller catches the
exception with the same token. No worker runs in the background.

### Repeat the cancellation study

The run used the Release JIT with default settings on an Apple M3 Max with 48 GiB of memory, macOS 27.3 Arm64,
.NET SDK 11.0.101 and runtime 11.0.1. Use a POSIX shell from the repository root. The commands replace the benchmark
entry point in two temporary copies and apply the patch below only to the second copy.

```sh
study=numerics/benchmarks/Axiotypic.Numerics.Benchmarks
tmp=$(mktemp -d)
for version in original probe; do
    mkdir -p "$tmp/$version"
    git archive da78a504 | tar -xf - -C "$tmp/$version"
    git archive e9f2a412 "$study/ClusteringBenchmarks.cs" | tar -xf - -C "$tmp/$version"
    head -n 3 "$study/Program.cs" > "$tmp/$version/$study/Program.cs"
    echo 'Axiotypic.Numerics.Benchmarks.ClusteringTrial.Run(args);' >> "$tmp/$version/$study/Program.cs"
done
sed -n '/^```diff$/,/^```$/p' numerics/benchmarks/Clustering-performance.md | sed '1d;$d' | (cd "$tmp/probe" && git apply -)
for version in original probe; do
    dotnet build "$tmp/$version/$study" -c Release -m:3 || exit 1
done
for version in original probe; do
    dotnet run --no-build --project "$tmp/$version/$study" -c Release -- "$version" "$tmp/results" || exit 1
done
echo "$tmp/results"
```

The CSV files use microseconds. `original.csv` gives the original time and allocated bytes. `probe.csv` gives the
four complete call times, phase totals, maximum gaps for the three policies, longest search and scan counts.
`stops.csv` gives request and detection locations, both delays and remaining work. A distance group is a block of
up to 128 left rows paired with one block of right rows, or one chunk of the input copy. The counts come from
the unstarted part of the complete trace.

### Temporary patch for the measured build

```diff
--- a/numerics/src/Axiotypic.Numerics/HierarchicalClustering.cs
+++ b/numerics/src/Axiotypic.Numerics/HierarchicalClustering.cs
@@ -19,2 +19,6 @@
 {
+    internal static Action<string> Mark { get; } = (Action<string>)AppContext.GetData("ClusterProbe")!;
+
+    private const int Batch = 262144;
+
     /// <summary>Clusters at least two rows. Ward linkage requires the Euclidean metric.</summary>
@@ -35,2 +39,3 @@

+        Mark("build");
         var distances = Distances.Pairwise(observations, metric);
@@ -51,3 +56,11 @@

-        return Build(distances.ToArray(), method, nameof(distances));
+        Mark("copy");
+        var copy = new double[distances.Length];
+        for (var start = 0; start < copy.Length; start += Batch)
+        {
+            Mark("chunk");
+            distances.Slice(start, Math.Min(Batch, copy.Length - start)).CopyTo(copy.AsSpan(start));
+        }
+
+        return Build(copy, method, nameof(distances));
     }
@@ -68,7 +81,12 @@

-        foreach (var distance in distances)
+        Mark("validate");
+        for (var start = 0; start < distances.Length; start += Batch)
         {
-            if (!double.IsFinite(distance) || distance < 0)
+            Mark("values");
+            foreach (var distance in distances.AsSpan(start, Math.Min(Batch, distances.Length - start)))
             {
-                throw new NumericsArgumentException("Clustering requires finite nonnegative distances.", name);
+                if (!double.IsFinite(distance) || distance < 0)
+                {
+                    throw new NumericsArgumentException("Clustering requires finite nonnegative distances.", name);
+                }
             }
@@ -76,2 +94,3 @@

+        Mark("setup");
         // The distance between slots i < j is at offsets[i] + j.
@@ -93,2 +112,3 @@
         {
+            Mark("merge");
             var active = slots.AsSpan(0, n - step);
@@ -105,2 +125,3 @@
             {
+                Mark("scan");
                 a = chain[length - 1];
@@ -132,2 +153,3 @@

+            Mark("update");
             if (a > b)
@@ -155,2 +177,3 @@

+        Mark("order");
         // Independent pairs can be discovered out of height order. Break ties by discovery order so
@@ -179,3 +202,5 @@

-        return new Dendrogram(merges);
+        var result = new Dendrogram(merges);
+        Mark("end");
+        return result;
     }
--- a/numerics/src/Axiotypic.Numerics/Distances.Lanes.cs
+++ b/numerics/src/Axiotypic.Numerics/Distances.Lanes.cs
@@ -47,2 +47,3 @@
         {
+            HierarchicalClustering.Mark("panel");
             var count = Math.Min(mostRows, b.Count - start);
@@ -51,2 +52,7 @@
             {
+                if (i > 0 && i % 128 == 0)
+                {
+                    HierarchicalClustering.Mark("strip");
+                }
+
                 var row = a.Get(i);
```

## Cancellation overloads

[ClusteringComparison](Axiotypic.Numerics.Benchmarks/ClusteringComparison.cs) repeats the five
[cases above](#inputs-and-checks) using the same generator, seed, Euclidean distances and average linkage.
It compares the library at `953f2f42` with the code that checks for cancellation. It runs each case three times
to warm up and records nine trials. The control saves one tree per case. The revised build rotates three calls
in each trial. All 360 complete trees matched the control, including the bits of each height, child IDs, counts
and leaf order. All 90 separate calls to `Distances.Pairwise` reproduced the distances. The driver checks the
bits of the supplied distances after each call, including all 126 cancellations.

### Cost of completing a call

Each cell gives **median elapsed milliseconds (median process CPU milliseconds)**. The control uses the
original library. The other columns use the revised library with the old signature, `CancellationToken.None`
and a live token that receives no request. From means `FromDistances`. Pairs means `Distances.Pairwise` alone,
including allocation of the result. It has no token overload. Bytes allocated on the calling thread were
the same for every complete call in a row.

| Case | Call | Control | Old signature | None | Live | Bytes |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| small | Fit | 0.080 (0.080) | 0.084 (0.085) | 0.084 (0.084) | 0.085 (0.083) | 21,720 |
| small | From | 0.032 (0.033) | 0.033 (0.033) | 0.033 (0.034) | 0.034 (0.035) | 21,720 |
| small | Pairs | 0.049 (0.050) | 0.052 (0.053) | n/a | n/a | 16,152 |
| ties | Fit | 0.888 (0.889) | 0.896 (0.897) | 0.892 (0.929) | 0.917 (1.037) | 282,840 |
| ties | From | 0.273 (0.281) | 0.294 (0.455) | 0.500 (0.527) | 0.302 (0.444) | 282,840 |
| ties | Pairs | 0.616 (0.616) | 0.619 (0.586) | n/a | n/a | 261,144 |
| large | Fit | 66.946 (27.624) | 95.549 (22.479) | 111.103 (23.314) | 111.738 (25.730) | 16,941,272 |
| large | From | 17.744 (17.136) | 87.439 (21.902) | 34.044 (16.813) | 69.474 (20.734) | 16,941,272 |
| large | Pairs | 7.972 (7.235) | 36.688 (7.359) | n/a | n/a | 16,769,048 |
| wide | Fit | 126.353 (55.507) | 281.273 (52.449) | 354.988 (56.050) | 357.617 (56.686) | 16,941,272 |
| wide | From | 46.245 (20.116) | 119.509 (17.365) | 117.644 (19.745) | 86.331 (16.714) | 16,941,272 |
| wide | Pairs | 96.031 (35.993) | 143.987 (36.828) | n/a | n/a | 16,769,048 |
| chain | Fit | 70.193 (28.593) | 169.689 (30.967) | 91.090 (24.400) | 107.622 (24.082) | 16,941,272 |
| chain | From | 64.118 (24.044) | 115.585 (22.346) | 108.278 (23.757) | 92.080 (22.046) | 16,941,272 |
| chain | Pairs | 4.173 (4.195) | 4.355 (4.358) | n/a | n/a | 16,769,048 |

Other jobs shared the machine. For the wide input, median elapsed time for `Fit` rose from 126 ms to 358 ms with a
live token. Process CPU time rose from 55.5 ms to 56.7 ms. For the large input, median CPU time for `FromDistances` rose
from 17.1 ms to 20.7 ms while that for `Fit` fell from 27.6 ms to 25.7 ms.

Process CPU time includes compilation and garbage collection. It can exceed elapsed time when several threads run.
The two builds ran in separate processes. These results cannot isolate the cost of a token check.

### Work after a request

Only canceled trials install an observer. It requests cancellation on the calling thread just after the
specified check, before the work that check allows. Starting another block or returning a tree fails the
trial. The times include the request, the remainder of the block and catching `OperationCanceledException`
with the caller's token. A long delay can include time waiting to run.

| Case | Call | Request | Median µs | Longest µs | Work after request |
| --- | --- | --- | ---: | ---: | --- |
| large | Fit | Build | 108.5 | 4,494.7 | 32,768 pairs |
| wide | Fit | Build | 494.0 | 1,227.0 | 32,768 pairs |
| wide | From | Copy | 160.7 | 218.1 | 262,144 doubles |
| wide | Fit | Validate | 134.1 | 3,581.7 | 262,144 doubles |
| wide | From | Validate | 138.9 | 11,220.3 | 262,144 doubles |
| chain | Fit | Search | 68.2 | 76.6 | 32 scans |
| chain | From | Search | 70.7 | 122.5 | 32 scans |

In block two of the vectorized path, 128 left rows paired with 256 right rows before the next check.
That skipped 2,030,720 pairs and all validation. Stopping in chunk two of either copying or validation
skipped the remaining 1,571,840 doubles in that pass. A stop before scan 33 left 1,984 of the first
search's 2,048 scans undone. All these requests prevented every merge.

### Repeat the comparison

The run used the same Apple M3 Max, .NET SDK 11.0.101 and Release JIT settings as the earlier study.
From the repository root, use a POSIX shell. The temporary revised project grants the benchmark access to
the internal observer. Complete calls use the public APIs. The CSV files record microseconds and bytes.
The allocation count for cancellations covers the whole call including the observer and exception.

```sh
study=numerics/benchmarks/Axiotypic.Numerics.Benchmarks
lib=numerics/src/Axiotypic.Numerics
tmp=$(mktemp -d)
for version in control revised; do
    mkdir -p "$tmp/$version"
    git archive 953f2f42 | tar -xf - -C "$tmp/$version"
    cp "$study"/Clustering*.cs "$tmp/$version/$study/"
    head -n 3 "$study/Program.cs" > "$tmp/$version/$study/Program.cs"
done
echo 'Axiotypic.Numerics.Benchmarks.ClusteringComparison.Run(args[0]);' >> "$tmp/control/$study/Program.cs"
cp "$lib"/HierarchicalClustering.cs "$lib"/Distances.Matrix.cs "$lib"/Distances.Lanes.cs "$tmp/revised/$lib/"
cat "$lib"/PublicAPI.Shipped.txt "$lib"/PublicAPI.Unshipped.txt |
    grep -F 'static Axiotypic.Statistics.HierarchicalClustering.' |
    grep -F 'System.Threading.CancellationToken cancellationToken)' >> "$tmp/revised/$lib/PublicAPI.Unshipped.txt"
project="$tmp/revised/$lib/Axiotypic.Numerics.csproj"
sed '/Include="Axiotypic.Numerics.Tests"/a\
    <InternalsVisibleTo Include="Axiotypic.Numerics.Benchmarks" />
' "$project" > "$tmp/project"
mv "$tmp/project" "$project"
cat >> "$tmp/revised/$study/Program.cs" <<'EOF'
using Axiotypic.Numerics;
using Axiotypic.Numerics.Benchmarks;

ClusteringComparison.Run(args[0], (rows, distances, token, started) =>
{
    const LinkageMethod method = LinkageMethod.Average;
    const DistanceMetric metric = DistanceMetric.Euclidean;
    if (started is null)
    {
        return distances.IsEmpty
            ? HierarchicalClustering.Fit(rows, method, metric, token)
            : HierarchicalClustering.FromDistances(distances, method, token);
    }

    var cancellation = new ClusteringCancellation(token, Observe(started));
    return distances.IsEmpty
        ? HierarchicalClustering.FitCore(rows, method, metric, cancellation)
        : HierarchicalClustering.FromDistancesCore(distances, method, cancellation);
});

static Action<ClusteringStep> Observe(Action<string> started) => step => started(step.ToString());
EOF
for version in control revised; do
    dotnet build "$tmp/$version/$study" -c Release -m:3 || exit 1
done
for version in control revised; do
    dotnet run --no-build --project "$tmp/$version/$study" -c Release -- "$tmp/results" || exit 1
done
echo "$tmp/results"
```
