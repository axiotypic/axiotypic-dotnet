# Tensor reduction benchmarks

Each call reduces 128 vectors in a rank-three tensor of four batches and 32 channels. Length is the number of
observations per vector. Contiguous inputs use the last dimension. Strided inputs interleave the channels so
consecutive observations are 32 elements apart. The mean uses 32-bit integers and the variance uses doubles. The
scalar mean accumulates in a 64-bit integer. The variance baseline calls the existing span kernel once per vector.
All methods reuse the output array.

## Measurements

For length 1,024 the contiguous SIMD mean took 7.78 µs versus 27.66 µs for the scalar loop.
The strided mean took 57.56 µs, including gathering each vector into pooled storage.
At length 16 the contiguous mean took 442 ns and the scalar loop 484 ns.

The variance adds the squared deviations in eight running sums with SIMD. For length 1,024 the contiguous variance took
24.55 µs, close to the 25.04 µs for calling the span kernel once per vector. The strided variance took 106.00 µs with
a copy of each vector in pooled storage. Strided vectors of doubles that start at neighboring elements, as here, are
reduced together without that copy, and these measurements do not include that.

| Method | Length | Mean | StdDev | Allocated |
| --- | ---: | ---: | ---: | ---: |
| ScalarMean | 16 | 483.8 ns | 1.53 ns | 0 B |
| ContiguousMean | 16 | 442.1 ns | 9.72 ns | 0 B |
| StridedMean | 16 | 2,306.7 ns | 46.36 ns | 0 B |
| ScalarMean | 1024 | 27,661.5 ns | 24.14 ns | 0 B |
| ContiguousMean | 1024 | 7,775.8 ns | 368.12 ns | 0 B |
| StridedMean | 1024 | 57,561.8 ns | 1,628.97 ns | 0 B |
| SpanVariance | 16 | 1,191.9 ns | 8.70 ns | 0 B |
| ContiguousVariance | 16 | 1,481.4 ns | 17.19 ns | 0 B |
| StridedVariance | 16 | 4,077.9 ns | 20.76 ns | 0 B |
| SpanVariance | 1024 | 25,044.6 ns | 624.64 ns | 0 B |
| ContiguousVariance | 1024 | 24,546.7 ns | 203.40 ns | 0 B |
| StridedVariance | 1024 | 105,999.1 ns | 2,464.31 ns | 0 B |

## Reproduce

The [benchmark source](Axiotypic.Numerics.Benchmarks/TensorReductionBenchmarks.cs) runs in Release mode. Mean and
standard deviation are per call. Allocation is managed memory per call after warmup. The measurements used an Intel Core
Ultra 9 285H on Windows 11 with .NET 11.0.1 x64, SDK 11.0.101 and BenchmarkDotNet 0.16.0-preview.2. Each case ran in
its own process on two performance cores, which `--affinity 12288` selects on that processor. Leave that option out on
another. This short run is a local baseline. Machine load and runtime changes can affect the timings.

From the repository root, run the following command.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*TensorReductionBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --affinity 12288 `
    --artifacts BenchmarkDotNet.Artifacts/TensorReductionBenchmarks
```
