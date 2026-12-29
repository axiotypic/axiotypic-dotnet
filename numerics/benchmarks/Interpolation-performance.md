# Interpolation and smoothing benchmarks

Length is the number of irregularly spaced sample knots and the number of queries. The input uses PCG64-DXSM with
seed 946. Spline fits use not-a-knot boundaries. Evaluation reuses a fitted curve and an output buffer. Queries are
ordered except in the random spline case.

The smoothing benchmarks use a separate, evenly spaced sinusoid with a higher frequency component. The simple
average uses 31 samples per complete window and the exponential average uses a weight of 0.125. Savitzky–Golay
uses a 31-sample cubic fit.

- `CreateSavitzkyGolay` measures construction alone. Its window and degree stay the same for both signal lengths.
- `FitAndSmooth` constructs the filter and returns a new output array.
- `Smooth` and `Differentiate` reuse a filter and a destination buffer. Both
  interpolate the ends. The first derivative uses a sample interval of 0.125.
- `SmoothMirror` reflects the signal across both ends.

`EvaluateLinearZeros` reads straight segments between 1 and −1 at their midpoints, where every result is exactly zero.
`DifferentiateSpline` takes slopes at the ordered queries. `IntegrateSpline` returns one area over all the knots.

`FitPeriodicSpline` fits the same samples, except that the last value repeats the first. `EvaluatePeriodicSpline` moves
the ordered queries 100 times the length to the right, so that each one must first find its place in the first period.
`SolvePchip` finds the one place where a rising PCHIP curve has a given value.

## Measurements

Fitting the cubic spline to 4,096 knots took 48.4 µs. Evaluating 4,096 ordered queries took 15.3 µs. Ordered queries can
reuse the previous interval or advance to the next one. Scattered queries usually require a binary search. The search
does not branch on each comparison, so scattered queries do not slow it down through wrong branch predictions.

On 4,096 samples the one-shot Savitzky–Golay smoother took 14.6 µs and allocated 35,408 bytes. Reusing the filter and
output buffer took 12.8 µs for smoothing and 15.0 µs for the first derivative. Away from the ends, the filter computes
several outputs at once with SIMD. Batch interpolation, both moving averages and the reused filters reported zero
managed allocation after warmup on these signals.

In the first table, the times of `EvaluateSplineRandom` and `SmoothMirror` are older than the current code. The
[second table](#repeating-curves-akima-fits-and-solving) has newer times for random queries. The current code filters the
padded ends with SIMD. On a shared x64 Linux machine, a mirrored signal of 1,000 samples with a 101-sample window took
18 µs instead of 46 µs.

| Method | Length | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| FitLinear | 128 | 418.2 ns | 3.89 ns | 2176 B |
| FitSpline | 128 | 1,535.5 ns | 61.31 ns | 3224 B |
| FitPchip | 128 | 1,081.7 ns | 2.97 ns | 3224 B |
| EvaluateLinear | 128 | 417.7 ns | 0.82 ns | 0 B |
| EvaluateSpline | 128 | 489.8 ns | 0.82 ns | 0 B |
| EvaluatePchip | 128 | 596.5 ns | 11.48 ns | 0 B |
| EvaluateSplineRandom | 128 | 1,258.2 ns | 8.20 ns | 0 B |
| SimpleMovingAverage | 128 | 496.1 ns | 2.59 ns | 0 B |
| ExponentialMovingAverage | 128 | 152.8 ns | 2.17 ns | 0 B |
| CreateSavitzkyGolay | 128 | 1,017.0 ns | 5.62 ns | 2616 B |
| FitAndSmooth | 128 | 1,966.9 ns | 6.93 ns | 3664 B |
| Smooth | 128 | 906.9 ns | 6.49 ns | 0 B |
| Differentiate | 128 | 925.0 ns | 3.98 ns | 0 B |
| SmoothMirror | 128 | 2,856.9 ns | 5.75 ns | 0 B |
| FitLinear | 4096 | 14,933.3 ns | 518.33 ns | 65664 B |
| FitSpline | 4096 | 48,357.0 ns | 148.30 ns | 98456 B |
| FitPchip | 4096 | 39,423.6 ns | 839.02 ns | 98456 B |
| EvaluateLinear | 4096 | 13,016.4 ns | 88.04 ns | 0 B |
| EvaluateSpline | 4096 | 15,323.7 ns | 306.54 ns | 0 B |
| EvaluatePchip | 4096 | 18,661.8 ns | 50.60 ns | 0 B |
| EvaluateSplineRandom | 4096 | 248,475.9 ns | 1,383.38 ns | 0 B |
| SimpleMovingAverage | 4096 | 17,662.0 ns | 64.52 ns | 0 B |
| ExponentialMovingAverage | 4096 | 5,945.6 ns | 4.51 ns | 0 B |
| CreateSavitzkyGolay | 4096 | 989.9 ns | 0.86 ns | 2616 B |
| FitAndSmooth | 4096 | 14,560.4 ns | 79.80 ns | 35408 B |
| Smooth | 4096 | 12,796.6 ns | 17.39 ns | 0 B |
| Differentiate | 4096 | 14,989.8 ns | 29.83 ns | 0 B |
| SmoothMirror | 4096 | 14,990.9 ns | 71.04 ns | 0 B |

### Repeating curves, Akima fits and solving

These are the means of two runs on a shared x64 Linux machine, in microseconds.

| Method | Length | Time | Allocated |
| --- | ---: | ---: | ---: |
| FitLinear | 128 | 0.57, 0.46 | 2.13 KB |
| FitSpline | 128 | 2.61, 2.60 | 3.15 KB |
| FitPchip | 128 | 2.17, 2.18 | 3.15 KB |
| FitPeriodicSpline | 128 | 3.84, 3.83 | 3.15 KB |
| FitAkima | 128 | 1.37, 1.32 | 3.15 KB |
| EvaluateLinear | 128 | 0.94, 0.90 | 0 B |
| EvaluateSpline | 128 | 1.12, 1.12 | 0 B |
| EvaluatePchip | 128 | 1.29, 1.29 | 0 B |
| EvaluateSplineRandom | 128 | 3.17, 2.54 | 0 B |
| EvaluateLinearZeros | 128 | 1.30, 1.05 | 0 B |
| EvaluatePeriodicSpline | 128 | 3.57, 3.90 | 0 B |
| DifferentiateSpline | 128 | 1.03, 1.33 | 0 B |
| IntegrateSpline | 128 | 1.03, 0.88 | 0 B |
| SolvePchip | 128 | 1.73, 1.84 | 200 B |
| FitLinear | 4096 | 19.8, 19.4 | 64.13 KB |
| FitSpline | 4096 | 73.1, 79.1 | 96.15 KB |
| FitPchip | 4096 | 68.1, 67.2 | 96.15 KB |
| FitPeriodicSpline | 4096 | 133, 126 | 96.15 KB |
| FitAkima | 4096 | 44.5, 44.0 | 96.15 KB |
| EvaluateLinear | 4096 | 29.8, 29.6 | 0 B |
| EvaluateSpline | 4096 | 27.9, 34.9 | 0 B |
| EvaluatePchip | 4096 | 40.6, 40.0 | 0 B |
| EvaluateSplineRandom | 4096 | 253, 202 | 0 B |
| EvaluateLinearZeros | 4096 | 42.7, 33.3 | 0 B |
| EvaluatePeriodicSpline | 4096 | 90.2, 109 | 0 B |
| DifferentiateSpline | 4096 | 46.3, 39.5 | 0 B |
| IntegrateSpline | 4096 | 36.5, 36.2 | 0 B |
| SolvePchip | 4096 | 54.6, 50.6 | 200 B |

A periodic fit solves the same equations as a natural spline, and solves them once more to join the ends. A query far
from the samples takes about three times as long as one inside them, because finding its place in the first period needs
a division and corrections for rounding. It still allocates nothing, except for a point so close to the join or a knot
that only exact arithmetic tells on which side it is.

`Solve` looks at every interval, which took 12 to 15 ns each here. It skips an interval that cannot reach the value. Its
200 bytes are the list and array that hold the result.

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/InterpolationBenchmarks.cs) runs in Release mode. Mean and standard
deviation are per call. Allocation is managed memory per call after warmup. Except where the text names another machine,
the measurements used an Intel Core Ultra 9 285H on Windows 11 with .NET 11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet
0.16.0-preview.2. Each case ran in its own process on two performance cores, which `--affinity 12288` selects on that
processor. Leave that option out on another. This short run is a local baseline. Machine load and runtime changes can
affect the timings.

From the repository root, run the following command.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*InterpolationBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/InterpolationBenchmarks
```
