# Time and memory of k-means

[`Clusterers.KMeans`](../src/Axiotypic.MachineLearning/README.md#divide-rows-into-clusters) compares rows with centers in
blocks. Each worker holds the distances of at most 256 rows and 256 centers, which take 512 KiB. It then keeps only the
closest center of each row. The [study](KMeansStudy.cs) checks what this saves. It also assigns the same rows from one
matrix with every distance, and stops with an error if any row gets another cluster.

With 200,000 rows and 512 clusters, the matrix of all distances raised the peak memory of the process by 784 MiB. The
blocks raised it by 4 MiB and took less than half the time.

## Assign rows

One worker assigned 200,000 rows of 10 features. The peak is the growth in the peak memory of the process during the
first call. It includes the code that the runtime compiles.

| Clusters | Blocks, time (ms) | All distances, time (ms) | Blocks, peak (MiB) | All distances, peak (MiB) |
| ---: | ---: | ---: | ---: | ---: |
| 8 | 52.9 | 30.4 | 2.0 | 14.1 |
| 64 | 87.9 | 98.6 | 3.1 | 99.7 |
| 512 | 353.7 | 801.3 | 3.9 | 783.6 |

The blocks took longer with 8 clusters. The work for each block is then large next to its 2,048 distances.

## Fit the centers

Each fit started from given centers and stopped at a tolerance of 0.01, after three to six iterations. The last column
shows the memory that a matrix with every distance would need.

| Rows | Features | Clusters | Workers | Time per iteration (ms) | Allocated (MiB) | Peak growth (MiB) | All distances (MiB) |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 200,000 | 10 | 8 | 1 | 31.4 | 2.4 | 15.0 | 12.2 |
| 200,000 | 10 | 64 | 1 | 65.6 | 2.8 | 18.0 | 97.7 |
| 200,000 | 10 | 512 | 1 | 392.8 | 5.5 | 20.4 | 781.2 |
| 200,000 | 10 | 8 | 4 | 19.6 | 2.8 | 24.3 | 12.2 |
| 200,000 | 10 | 64 | 4 | 41.1 | 3.2 | 24.1 | 97.7 |
| 200,000 | 10 | 512 | 4 | 156.6 | 8.0 | 28.5 | 781.2 |
| 50,000 | 10 | 64 | 4 | 17.4 | 1.3 | 21.2 | 24.4 |
| 50,000 | 100 | 64 | 4 | 62.2 | 2.7 | 21.9 | 24.4 |

A fit keeps the closest center of each row and its squared distance. They take 12 bytes per row, or 2.3 MiB for 200,000
rows. The rest of the allocation holds the centers and the two sets of sums behind the next ones. Up to 32 parts of the
rows each have their own sums, so this part grows with the number of clusters and features. The memory for distances
grows only with the number of workers.

Four workers took 40% to 63% of the time of one. The gain was largest with 512 clusters.

## The default tolerance

A start can go on for hundreds of iterations while the sum of squared distances hardly changes. These starts divided
100,000 rows of 10 uniform features into 8 clusters. Uniform rows have no groups, so they are a hard case.

| Seed | Iterations, no tolerance | Iterations, 10⁻⁵ | Sum, no tolerance | Sum, 10⁻⁵ |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 467 | 60 | 62,648.8 | 62,715.0 |
| 2 | 253 | 76 | 62,739.1 | 62,755.1 |
| 3 | 319 | 76 | 62,659.5 | 62,771.9 |
| 4 | 215 | 128 | 62,590.5 | 62,595.4 |
| 5 | 165 | 79 | 62,645.4 | 62,654.2 |

The default tolerance of 10⁻⁵ gave sums that were 0.01% to 0.2% larger. The starts without a tolerance differed from each
other by up to 0.24%, so another start can matter more than the last iterations of one. Set the tolerance to 0 to run
them anyway.

## Reproduce the study

Run these commands from the repository root. The first one takes about 45 seconds and prints one line per case, each from
a fresh process. To run one case, add its zero-based index. The second one prints the table of tolerances.

```shell
dotnet run --file learning/benchmarks/KMeansStudy.cs -c Release --
dotnet run --file learning/benchmarks/KMeansStudy.cs -c Release -- tolerance
```

The features are uniform on [0, 1), from Philox seed 1493. The first rows are the first centers. Each process times one
call and then five more. The tables use the median of those five, and then the median of three runs of the study. The
peaks are the largest of the three runs. The table of fits comes from three later runs than the table of assignments.

These figures are indicative only. They come from a shared virtual machine (four cores of an Intel Xeon at 2.1 GHz,
Linux, .NET SDK 11.0.101) on December 30, 2026, with Release JIT and the default runtime settings. Between runs, the
times differed by up to 63%. The first call in a process took 1.0 to 3.3 times as long as a later one.
