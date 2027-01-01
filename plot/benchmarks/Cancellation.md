# Canceling a figure

Run the [measurement](Axiotypic.Plot.Benchmarks/CancellationMeasurements.cs) from the repository root.

```shell
dotnet run --project plot/benchmarks/Axiotypic.Plot.Benchmarks -c Release -- --cancellation
```

The [point benchmark](Axiotypic.Plot.Benchmarks/PlotBenchmarks.cs) supplies 100,000 double pairs. For zero-based row
`i`, x is `10.0 * i / 99999` and y is `2 * x + sin(i)`. The 640 by 480 page uses DejaVu Sans Regular at size 12 and
invariant labels. Each worker has its own pixel buffer at scale 1, with a stride of 2,560 bytes. Preparation starts with
the figure, layout with the prepared figure and `Rasterizer.RenderInto` with the same finished picture. Preparation is
also measured for statistics of a million values.

Layout and raster rendering were measured on Windows x64 with 32 logical processors. Preparation was measured on Linux x64
with 4 logical processors of an Intel Xeon at 2.3 GHz. Do not compare times between the two machines. Both used SDK
11.0.101 and runtime 11.0.1. This is repeated Release JIT work with the default runtime settings. One or two dedicated
threads start together. Each runs the whole phase once. Thread creation, source data and output buffers are outside the
timer. The driver interleaves modes, warms up twice per combination and takes the median of five trials. Another 40
layouts warm up the code before the layout comparison.

## Completed work

Elapsed time runs from the first worker starting to the last returning. Bytes are the mean per worker
in each trial from `GC.GetAllocatedBytesForCurrentThread`. Plain layout uses the original overload.
Observed work receives a token that can be canceled but stays live.

| Phase | Workers | Plain (ms) | Observed (ms) | Plain (bytes) | Observed (bytes) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Layout | 1 | 22.972 | 23.725 | 7,547,664 | 7,547,744 |
| Layout | 2 | 21.877 | 22.951 | 7,547,448 | 7,547,420 |
| Raster | 1 | 249.507 | 320.234 | 17,142,736 | 17,142,736 |
| Raster | 2 | 255.776 | 259.032 | 17,143,020 | 17,145,804 |

## Interrupted work

The controller waits until all workers signal entry to the phase, then requests cancellation after the
indicated delay. Stop time runs from the request to the last worker returning, or zero if all had finished.
A boundary trial withholds the token until the phase ends. Counts cover all five trials.

| Phase | Workers | Request (ms) | Stop (ms) | Canceled | Finished after request | Finished before request |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Layout, boundary | 1 | 1 | 21.523 | 0 | 5 | 0 |
| Layout, boundary | 2 | 1 | 20.393 | 0 | 10 | 0 |
| Layout | 1 | 1 | 1.065 | 5 | 0 | 0 |
| Layout | 2 | 1 | 0.946 | 10 | 0 | 0 |
| Layout | 1 | 10 | 0.452 | 5 | 0 | 0 |
| Layout | 2 | 10 | 0.593 | 10 | 0 | 0 |
| Raster | 1 | 1 | 0.116 | 5 | 0 | 0 |
| Raster | 2 | 1 | 0.380 | 10 | 0 | 0 |
| Raster | 1 | 100 | 0.070 | 5 | 0 | 0 |
| Raster | 2 | 100 | 0.072 | 10 | 0 | 0 |

Layout checks the token during the scans of both axes, the sort of unordered y positions and the drawing of the marks.
The sort also checks it inside the comparison. Raster rendering already checks a token. The driver waits for the
interrupted renderers to return, then compares a complete redraw into each reused buffer with a fresh rendering.

## Preparation

Each figure has one layer. Every one but the scatter plot and the contours takes a million values,
`sin(i) + sin(0.7 * i)` for row `i`. The box plot and the violin plot split them into eight categories, and the bars count
the rows of those categories. The histogram has 40 bins. The contours come from a function on a grid of 1,000 by 1,000.

One worker prepared each figure. The stop request came 1 ms after the start. Stop time runs from the request to the return
of the call, for a token withheld until the end and for a token passed to `Prepare`.

| Figure | Plain (ms) | Observed (ms) | Stop, withheld (ms) | Stop, passed (ms) |
| --- | ---: | ---: | ---: | ---: |
| Points, 100,000 | 0.907 | 0.964 | — | — |
| Histogram | 22.084 | 22.680 | 20.878 | 0.054 |
| Counts | 23.950 | 23.714 | 21.471 | 0.053 |
| Box plot | 143.548 | 146.821 | 141.700 | 0.049 |
| Violin plot | 1,471.031 | 1,476.223 | 1,487.871 | 0.049 |
| Empirical distribution | 483.543 | 465.441 | 502.268 | 0.046 |
| Contours | 78.499 | 83.988 | 77.643 | 1.159 |

All five trials of each statistic stopped when it had the token. The scatter plot had finished before each request.
`Prepare()` calls the same code with `CancellationToken.None`, so the plain times include the checks too. A separate
comparison with a build that has no checks used 300,000 rows of normal random values, a contour grid of 273 by 273 and
two runs of each build. Each time is the median of nine.

| Figure | No checks (ms) | Checks, no token (ms) | Checks, live token (ms) |
| --- | ---: | ---: | ---: |
| Points | 1.98, 2.50 | 2.19, 3.13 | 2.34, 3.34 |
| Histogram | 9.73, 10.13 | 9.99, 10.30 | 10.05, 10.25 |
| Counts | 5.69, 5.29 | 6.50, 6.29 | 6.79, 6.48 |
| Box plot | 46.93, 45.95 | 50.00, 47.83 | 51.22, 49.92 |
| Violin plot | 355.18, 351.25 | 363.85, 357.82 | 363.54, 359.77 |
| Empirical distribution | 116.03, 125.13 | 116.12, 115.54 | 125.74, 116.38 |
| Contours | 4.93, 4.99 | 5.68, 5.51 | 6.03, 5.98 |

The checks cost the largest share where the work for each row is smallest. Without a token, points, counts and
contours took between 10 and 25 percent longer, which is less than 1 ms here. The times for points vary most between
runs.

These stop times describe a request early in the work, while it scans rows. A request during the density estimate of a
violin plot waits for that category to finish, because `KernelDensity.Estimate` takes no token. The best of four calls
took about 62 ms for 125,000 normal random values, the size of each category here, and about 350 ms for a million.

## Limits

These times describe these workloads and machines. They give no deadline for other figures, fonts or hosts.
See [how to replace a preview](../../docs/plotting-rendering.md#replacing-a-preview) for the display check.
