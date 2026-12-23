# Batch loss and gradient performance

[LossBenchmarks](Axiotypic.Numerics.Benchmarks/LossBenchmarks.cs) measures the
[mean loss and score derivatives](../Optimization.md#batch-losses) together. Each call
validates its inputs and writes to an existing buffer. The measurements exclude the matrix
products that produce scores or propagate derivatives to the parameters, and the
[optimizer step](Stochastic-optimizers-performance.md).

All 16 cases measured zero managed bytes allocated per warm call. Times are mean ±
standard deviation in microseconds per batch.

| Loss | Rows | float (µs) | double (µs) |
| --- | ---: | ---: | ---: |
| Half-squared error | 32 | 0.2333 ± 0.0030 | 0.2104 ± 0.0021 |
| Binary cross-entropy | 32 | 0.8330 ± 0.0286 | 0.7966 ± 0.0123 |
| Multiclass | 32 | 9.083 ± 0.949 | 8.697 ± 0.113 |
| Multiclass, padded | 32 | 8.373 ± 0.654 | 8.960 ± 0.127 |
| Half-squared error | 512 | 3.173 ± 0.088 | 3.309 ± 0.100 |
| Binary cross-entropy | 512 | 11.937 ± 0.197 | 15.152 ± 0.024 |
| Multiclass | 512 | 155.749 ± 5.382 | 153.775 ± 1.927 |
| Multiclass, padded | 512 | 154.816 ± 4.286 | 152.307 ± 2.084 |

The multiclass rows are older than the current code, which computes each exponential once and
reads each row as a span. On a shared x64 Linux machine with AVX-512, it took about half the time
of the code that the table measures.

The multiclass cases have ten scores per row, with either zero or three padding elements
after each input row. Setup checks the all-zero losses analytically and verifies that both
layouts produce identical losses and derivatives on seeded data. The small timing differences
between layouts on this machine do not establish a preferred stride.

## Reproduce

Use a clean checkout. BenchmarkDotNet locates the benchmark project by name and can also
find copies under old build artifacts.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*LossBenchmarks*" --job Short `
    --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/Losses
```

BenchmarkDotNet 0.16.0-preview.2 ran one launch on an Intel Core Ultra 9 285H under
Windows 11, .NET 11.0.1 x64, SDK 11.0.101. Each case used three warm-ups and five
measurement iterations targeting 150 ms.
