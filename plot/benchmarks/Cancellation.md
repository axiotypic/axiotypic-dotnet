# Replacing a dense scatter plot

Run the [measurement](Axiotypic.Plot.Benchmarks/CancellationMeasurements.cs) from the repository root.

```shell
dotnet run --project plot/benchmarks/Axiotypic.Plot.Benchmarks -c Release -- --cancellation
```

The [point benchmark](Axiotypic.Plot.Benchmarks/PlotBenchmarks.cs) supplies 100,000 double pairs. For zero-based row
`i`, x is `10.0 * i / 99999` and y is `2 * x + sin(i)`. The 640 by 480 page uses DejaVu Sans Regular at size 12 and
invariant labels. Each worker has its own pixel buffer at scale 1, with a stride of 2,560 bytes. Preparation starts with
the figure, layout with the prepared figure and `Rasterizer.RenderInto` with the same finished picture.

Measured on Windows x64 with 32 logical processors, SDK 11.0.101 and runtime 11.0.1. This is repeated Release JIT work
with the default runtime settings. One or two dedicated threads start together. Each runs the whole phase once. Thread
creation, source data and output buffers are outside the timer. The driver interleaves modes, warms up twice per
combination and takes the median of five trials. Another 40 layouts warm up the code before the layout comparison.

## Completed work

Elapsed time runs from the first worker starting to the last returning. Bytes are the mean per worker
in each trial from `GC.GetAllocatedBytesForCurrentThread`. Plain layout uses the original overload.
Observed work receives a token that can be canceled but stays live.

| Phase | Workers | Plain (ms) | Observed (ms) | Plain (bytes) | Observed (bytes) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Prepare | 1 | 0.998 | — | 2,064 | — |
| Prepare | 2 | 1.004 | — | 2,064 | — |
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
| Prepare, boundary | 1 | 1 | 0 | 0 | 1 | 4 |
| Prepare, boundary | 2 | 1 | 0 | 0 | 2 | 8 |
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

Layout was the longest uninterrupted phase. A request early in layout could wait for both axis scans, the sort of
unordered y positions and the drawing of all the marks. Layout now checks the token during those passes, including
inside the comparison. Preparation remains a single call. For these points, 12 of 15 preparations had already finished
at the 1 ms request. Raster rendering already checks a token. The driver waits for the interrupted renderers to return,
then compares a complete redraw into each reused buffer with a fresh rendering.

The figures describe this workload and machine. They give no deadline for other figures, fonts or hosts.
See [how to replace a preview](../../docs/plotting-rendering.md#replacing-a-preview) for the display check.
