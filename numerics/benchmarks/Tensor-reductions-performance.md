# Tensor reduction benchmarks

Each call reduces 128 vectors in a rank-three tensor of four batches and 32 channels.
Length is the number of observations per vector. Contiguous inputs use the last dimension.
Strided inputs interleave the channels so consecutive observations are 32 elements apart.
The mean uses 32-bit integers and the variance uses doubles. The scalar mean accumulates
in a 64-bit integer. The variance baseline calls the existing span kernel once per vector.
All methods reuse the output array.

## Measurements

For length 1,024 the contiguous SIMD mean took 7.30 µs versus 30.19 µs for the scalar loop.
The strided mean took 56.18 µs, including gathering each vector into pooled storage.
At length 16 the mean timings varied enough that the contiguous and scalar results should
be treated as comparable. The contiguous variance closely tracked the span kernel on long vectors.

| Method | Length | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| ScalarMean | 16 | 540.5 ns | 3.21 ns | 0 B |
| ContiguousMean | 16 | 547.7 ns | 138.15 ns | 0 B |
| StridedMean | 16 | 2,573.4 ns | 73.59 ns | 0 B |
| ScalarMean | 1024 | 30,192.9 ns | 302.14 ns | 0 B |
| ContiguousMean | 1024 | 7,304.9 ns | 153.55 ns | 0 B |
| StridedMean | 1024 | 56,179.6 ns | 425.44 ns | 0 B |
| SpanVariance | 16 | 1,841.2 ns | 11.87 ns | 0 B |
| ContiguousVariance | 16 | 2,158.4 ns | 14.48 ns | 0 B |
| StridedVariance | 16 | 3,622.0 ns | 79.96 ns | 0 B |
| SpanVariance | 1024 | 105,527.3 ns | 1,420.78 ns | 0 B |
| ContiguousVariance | 1024 | 104,830.5 ns | 610.63 ns | 0 B |
| StridedVariance | 1024 | 189,734.0 ns | 867.39 ns | 0 B |

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/TensorReductionBenchmarks.cs) runs in Release mode.
Mean and standard deviation are per call. Allocation is managed memory per call after warmup.
The measurements used an Intel Core Ultra 9 285H on Windows 11 with .NET 11.0.1 x64,
SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. This short run is a local baseline.
Machine load and runtime changes can affect the timings.

From the repository root, run the following command.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*TensorReductionBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --artifacts BenchmarkDotNet.Artifacts/TensorReductionBenchmarks
```
