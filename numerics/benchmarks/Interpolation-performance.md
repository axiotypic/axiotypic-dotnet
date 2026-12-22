# Interpolation and smoothing benchmarks

Length is the number of irregularly spaced sample knots and the number of queries.
The input uses PCG64-DXSM with seed 946. Spline fits use not-a-knot boundaries.
Evaluation reuses a fitted curve and an output buffer. Queries are ordered except
in the random spline case.

The smoothing benchmarks use a separate, evenly spaced sinusoid with a higher
frequency component. The simple average uses 31 samples per complete window
and the exponential average uses a weight of 0.125. Savitzky–Golay uses a
31-sample cubic fit.

- `CreateSavitzkyGolay` measures construction alone. Its window and degree stay
  the same for both signal lengths.
- `FitAndSmooth` constructs the filter and returns a new output array.
- `Smooth` and `Differentiate` reuse a filter and a destination buffer. Both
  interpolate the ends. The first derivative uses a sample interval of 0.125.
- `SmoothMirror` reflects the signal across both ends.

## Measurements

Fitting the cubic spline to 4,096 knots took 50.0 µs. Evaluating 4,096 ordered
queries took 14.3 µs, compared with 261.7 µs for random queries. Ordered queries
can reuse the previous interval or advance to the next one. Scattered queries
usually require a binary search.

On 4,096 samples the one-shot Savitzky–Golay smoother took 52.0 µs and allocated
35,584 bytes. Reusing the filter and output buffer took 47.8 µs for smoothing
and 48.4 µs for the first derivative. Batch interpolation, both moving
averages and the reused filters reported zero managed allocation after warmup
on these signals.

| Method | Length | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| FitLinear | 128 | 422.8 ns | 8.13 ns | 2176 B |
| FitSpline | 128 | 1,781.2 ns | 74.20 ns | 3224 B |
| FitPchip | 128 | 1,133.3 ns | 8.38 ns | 3224 B |
| EvaluateLinear | 128 | 392.0 ns | 1.48 ns | 0 B |
| EvaluateSpline | 128 | 487.3 ns | 2.78 ns | 0 B |
| EvaluatePchip | 128 | 579.8 ns | 1.20 ns | 0 B |
| EvaluateSplineRandom | 128 | 1,137.3 ns | 18.47 ns | 0 B |
| SimpleMovingAverage | 128 | 435.4 ns | 1.62 ns | 0 B |
| ExponentialMovingAverage | 128 | 147.9 ns | 0.48 ns | 0 B |
| CreateSavitzkyGolay | 128 | 1,570.7 ns | 71.51 ns | 2792 B |
| FitAndSmooth | 128 | 3,406.2 ns | 87.51 ns | 3840 B |
| Smooth | 128 | 1,867.6 ns | 33.81 ns | 0 B |
| Differentiate | 128 | 1,736.0 ns | 5.72 ns | 0 B |
| SmoothMirror | 128 | 4,922.2 ns | 37.81 ns | 0 B |
| FitLinear | 4096 | 16,421.9 ns | 496.82 ns | 65664 B |
| FitSpline | 4096 | 49,997.8 ns | 837.67 ns | 98456 B |
| FitPchip | 4096 | 38,010.3 ns | 439.13 ns | 98456 B |
| EvaluateLinear | 4096 | 12,232.1 ns | 48.97 ns | 0 B |
| EvaluateSpline | 4096 | 14,340.0 ns | 190.92 ns | 0 B |
| EvaluatePchip | 4096 | 17,564.9 ns | 201.47 ns | 0 B |
| EvaluateSplineRandom | 4096 | 261,708.0 ns | 1,575.81 ns | 0 B |
| SimpleMovingAverage | 4096 | 15,854.4 ns | 189.11 ns | 0 B |
| ExponentialMovingAverage | 4096 | 5,823.6 ns | 21.22 ns | 0 B |
| CreateSavitzkyGolay | 4096 | 1,506.8 ns | 20.04 ns | 2792 B |
| FitAndSmooth | 4096 | 51,995.2 ns | 664.65 ns | 35584 B |
| Smooth | 4096 | 47,830.2 ns | 290.00 ns | 0 B |
| Differentiate | 4096 | 48,410.7 ns | 840.90 ns | 0 B |
| SmoothMirror | 4096 | 50,227.4 ns | 276.96 ns | 0 B |

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/InterpolationBenchmarks.cs) runs in Release mode.
Mean and standard deviation are per call. Allocation is managed memory per call after warmup.
The measurements used an Intel Core Ultra 9 285H on Windows 11 with .NET 11.0.1 x64,
SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. This short run is a local baseline.
Machine load and runtime changes can affect the timings.

From the repository root, run the following command.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*InterpolationBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --artifacts BenchmarkDotNet.Artifacts/InterpolationBenchmarks
```
